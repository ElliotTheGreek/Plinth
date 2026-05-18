#if FLOWDOT_LIVEKIT
using LiveKit;
using LiveKit.Proto;
#endif

using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using UnityEngine;
using FlowDot.VR.Services;

namespace FlowDot.VR.LiveKit
{
    /// <summary>
    /// Coroutine-driven LiveKit Room glue for CallView. Lives on the
    /// CallView GameObject for the duration of one call. Hidden behind
    /// FLOWDOT_LIVEKIT — without the define, every method is a no-op so
    /// the project still compiles when the SDK isn't installed.
    ///
    /// Responsibilities (mirror of mobile useLiveCall):
    ///   - Connect a `LiveKit.Room` with the Hub-minted url + token.
    ///   - Publish the local microphone track (default device 0).
    ///   - Subscribe to remote audio tracks for playback.
    ///   - Forward `Room.DataReceived` JSON payloads to CallView.OnIncomingFrame.
    ///   - Send tool_permission_decision frames via LocalParticipant.PublishData.
    ///   - On Disconnect: stop mic, disconnect room, clean up audio sources.
    ///
    /// The `Room.Disconnected` and `Room.ConnectionStateChanged` events
    /// are surfaced via the OnDisconnected / OnError callbacks the caller
    /// passes to Connect().
    /// </summary>
    public class LiveKitRoomBinding : MonoBehaviour
    {
#if FLOWDOT_LIVEKIT
        Room _room;
        GameObject _micGo;
        MicrophoneSource _micSource;
        LocalAudioTrack _micTrack;
        readonly List<GameObject> _remoteAudioGos = new List<GameObject>();
        // Hold strong refs to each remote AudioStream so we can call
        // Dispose() in CleanupRoom. Without a reference we cannot release
        // the LiveKit FFI handles, the static event subscriptions
        // (FfiClient.AudioStreamEventReceived, MonoBehaviourContext.
        // OnApplicationPauseEvent) keep the instance pinned, and the
        // native ring buffer / resampler stay allocated for the rest of
        // the process lifetime — the original `_ = new AudioStream(...)`
        // pattern leaks a stream per remote track.
        readonly List<AudioStream> _remoteAudioStreams = new List<AudioStream>();
        bool _isConnected;
        Action<string> _onIncomingFrame;
        Action<string> _onError;
        Action _onDisconnected;
        Action<string, string> _onTranscript;
#endif

        public bool IsConnected
        {
            get
            {
#if FLOWDOT_LIVEKIT
                return _isConnected;
#else
                return false;
#endif
            }
        }

        // Fires when Unity reports OnApplicationPause(true) while a room is
        // connected. Quest pauses the activity for Guardian boundary, headset
        // removal, and system overlays. During the pause the LiveKit FFI keeps
        // decoding incoming audio at ~750 MB/s but Unity's audio thread is
        // parked, so AudioStream native buffers accumulate until Android's
        // lowmemorykiller SIGKILLs the process within ~15 s. Reference: device
        // log 2026-05-02 13:06:42 — 212 MB → 5.5 GB in 7 s. CallView listens
        // and posts livekit-end-session so the live_sessions row releases
        // (LIVE_007 quota cap parity, CALLING.md §15).
        public event Action OnPausedDuringCall;

        // Background-thread memory poller. Logs VmRSS / VmSize / VmSwap
        // every 250 ms via Android logcat — INDEPENDENT of Unity Update so
        // we still get readings while main thread is frozen on a layout
        // pass, GC, SDK lock, or pre-pause OS signal. The mem-pressure
        // breadcrumb in CallView.Update is bound by Unity's frame loop and
        // missed the actual leak window in the trace at 09:04:23-09:04:53.
        // Also acts as the Application.lowMemory backstop: subscribes on
        // the main thread, fires Disconnect when Unity reports OS memory
        // pressure (works even when our own OnApplicationPause doesn't get
        // a chance to dispatch).
        MemoryWatchdog _memWatch;

        // Tracks in-flight TextStreamReader objects so they get Disposed
        // even when Unity aborts our coroutines on GameObject destroy.
        // Unity does NOT run a coroutine's `finally` block when it
        // terminates the iterator due to host destruction — proven by
        // RoomBindingSubscriptionLeakTests. The registry runs Dispose in
        // its OWN OnDestroy, which Unity does call. Without this every
        // aborted text stream leaks one Rust-side FFI handle.
        CoroutineDisposalRegistry _disposalRegistry;

#if FLOWDOT_LIVEKIT
        // Per-second public-event rate counters. The SDK's FfiClient is
        // an internal class so we cannot subscribe to its FFI-thread
        // events directly (LiveKit asmdef only InternalsVisibleTo to
        // EditModeTests/PlayModeTests). Instead we count what we CAN
        // see from public hooks: Room.DataReceived (data-channel JSON
        // frames) increments here; AppendTranscript chunks increment
        // _transcriptChunkCount. The 1-Hz binding-tick reports both
        // along with Unity profiler values so a leak in native memory
        // (Profiler.GetTotalAllocatedMemoryLong climbs while
        // GetMonoUsedSizeLong stays flat) is distinguishable from a
        // leak in the C# heap.
        long _dataChannelEventCount;
        long _transcriptChunkCount;
        float _nextBindingTickAt;
#endif

        public IEnumerator Connect(
            string url, string token,
            Action<string> onIncomingFrame,
            Action onConnected,
            Action onDisconnected,
            Action<string> onError,
            Action<string, string> onTranscript = null)
        {
#if FLOWDOT_LIVEKIT
            _onIncomingFrame = onIncomingFrame;
            _onError = onError;
            _onDisconnected = onDisconnected;
            _onTranscript = onTranscript;

            // Start the memory watchdog before we touch the SDK so we have a
            // baseline reading from before any LiveKit allocations. The
            // watchdog runs on a background thread; its OnLowMemory event
            // fires on Unity's main thread (via Application.lowMemory) and
            // triggers a defensive disconnect.
            _memWatch = MemoryWatchdog.AttachTo(gameObject);
            _memWatch.OnLowMemory -= HandleLowMemoryDisconnect;
            _memWatch.OnLowMemory += HandleLowMemoryDisconnect;
            _memWatch.StartPolling();

            // Registry that disposes in-flight TextStreamReaders even when
            // Unity aborts our coroutines on GameObject destruction
            // (Unity coroutine `finally` does NOT run on abort — covered by
            // RoomBindingSubscriptionLeakTests). Without this every aborted
            // stream read leaks one Rust-side reader handle plus its
            // accumulated chunk buffer.
            if (_disposalRegistry == null)
                _disposalRegistry = gameObject.AddComponent<CoroutineDisposalRegistry>();

            _room = new Room();
            _room.DataReceived += OnDataReceived;
            _room.TrackPublished += OnTrackPublished;
            _room.TrackUnpublished += OnTrackUnpublished;
            _room.TrackSubscribed += OnTrackSubscribed;
            _room.Disconnected += OnRoomDisconnected;

            // AutoSubscribe=false is the load-bearing line. With it true
            // (the SDK default) the LiveKit FFI auto-subscribes to EVERY
            // remote track — including any video the agent worker might
            // publish (avatar feed, screen share, debug video) — and
            // begins decoding it. We never wire those tracks to a UI, so
            // the decoded frames pile up in native memory at hundreds of
            // MB/sec, blowing the process past Android's lowmemorykiller
            // threshold within seconds (observed: 156 MiB → 3.7 GB in 9 s
            // after a tool call triggered a long agent response).
            //
            // We opt-in via TrackPublished → SetSubscribed(true) only for
            // KindAudio publications below.
            var roomOpts = new global::LiveKit.RoomOptions
            {
                AutoSubscribe = false,
            };
            var c = _room.Connect(url, token, roomOpts);
            yield return c;
            if (c.IsError)
            {
                onError?.Invoke("LiveKit Connect failed");
                CleanupRoom();
                yield break;
            }
            // If the user tapped End during the Connect handshake, our
            // Disconnect → CleanupRoom may have already run and nulled _room.
            // Bail out before touching it again.
            if (_room == null)
            {
                TelemetryLogger.Warn("LiveKitBinding", "Connect resumed after teardown — aborting registration");
                yield break;
            }
            _isConnected = true;

            // Register a text-stream handler on the standard LiveKit Agents
            // transcription topic. The agent worker streams interim + final
            // transcript segments here for the user's STT and the agent's
            // own utterances. If the worker isn't using text streams (older
            // protocol path), nothing arrives — we still get tool events
            // and audio so the call functions, just no on-screen text.
            try
            {
                _room.RegisterTextStreamHandler("lk.transcription", (reader, identity) =>
                {
                    // Track the reader through CoroutineDisposalRegistry so it
                    // gets Disposed even when Unity aborts our coroutine on
                    // GameObject destroy. The plain `using` / `finally`
                    // pattern leaks one Rust-side reader handle per aborted
                    // stream — proven by RoomBindingSubscriptionLeakTests.
                    if (_disposalRegistry != null)
                    {
                        _disposalRegistry.StartTracked(reader, ConsumeTranscriptStream(reader, identity));
                    }
                    else
                    {
                        // Defensive: registry should always exist after Connect's
                        // setup, but if something went wrong fall back to the
                        // old pattern so we still attempt to dispose on normal
                        // completion.
                        StartCoroutine(CoroutineDisposal.UsingDispose(reader,
                            ConsumeTranscriptStream(reader, identity)));
                    }
                });
            }
            catch (Exception ex)
            {
                TelemetryLogger.Warn("LiveKitBinding", $"transcription handler register failed: {ex.Message}");
            }

            // Publish the local mic. Quest's RECORD_AUDIO permission is
            // already in AndroidManifest. If `Microphone.devices` is empty,
            // surface the error — caller decides what to do.
            if (Microphone.devices == null || Microphone.devices.Length == 0)
            {
                onError?.Invoke("No microphone device available");
                yield break;
            }

            _micGo = new GameObject("FlowDot_LiveKit_Mic");
            _micGo.transform.SetParent(transform, false);
            // The SDK's expected mic rate MUST match the rate Unity's audio
            // thread actually delivers — otherwise RtcAudioSource.OnAudioRead
            // detects the mismatch, logs a warning, and pushes the frame
            // through to the FFI anyway with the wrong metadata. On Quest 3
            // that contract violation compounds Rust-side allocations until
            // Android's lowmemorykiller SIGKILLs the process during the
            // second agent response (observed: 212 MB → 6.5 GB in 38 s).
            //
            // LiveKitMicConfig.ResolveSampleRate keeps iOS at the SDK's
            // 24 kHz default (mobile FlowDot ships with it) and matches
            // Unity's reported output rate everywhere else — that's 48 kHz
            // on Quest with our project's `m_SampleRate: 0` (system default)
            // and `Default Speaker Mode: 2` (Stereo). LiveKitMicConfigTests
            // is the regression guard.
            RtcAudioSource.DefaultMicrophoneSampleRate = (uint)LiveKitMicConfig
                .ResolveSampleRate(Application.platform, AudioSettings.outputSampleRate);
            _micSource = new MicrophoneSource(Microphone.devices[0], _micGo);
            _micTrack = LocalAudioTrack.CreateAudioTrack("flowdot-mic", _micSource, _room);

            var pubOptions = new TrackPublishOptions
            {
                AudioEncoding = new AudioEncoding { MaxBitrate = 64000 },
                Source = TrackSource.SourceMicrophone,
            };
            var pub = _room.LocalParticipant.PublishTrack(_micTrack, pubOptions);
            yield return pub;
            if (pub.IsError)
            {
                onError?.Invoke("Failed to publish microphone");
                yield break;
            }

            _micSource.Start();

            TelemetryLogger.Info("LiveKitBinding", "Connected + mic published");
            onConnected?.Invoke();
#else
            TelemetryLogger.Warn("LiveKitBinding", "Connect() called without FLOWDOT_LIVEKIT define");
            onError?.Invoke("LiveKit SDK not installed (define FLOWDOT_LIVEKIT)");
            yield break;
#endif
        }

        public void PublishDecisionJson(string json)
        {
#if FLOWDOT_LIVEKIT
            if (_room == null || !_isConnected) return;
            if (string.IsNullOrEmpty(json)) return;
            try
            {
                var bytes = Encoding.UTF8.GetBytes(json);
                _room.LocalParticipant.PublishData(bytes, reliable: true);
            }
            catch (Exception ex)
            {
                TelemetryLogger.Error("LiveKitBinding", ex);
            }
#endif
        }

        public void SetMicMuted(bool muted)
        {
#if FLOWDOT_LIVEKIT
            // The simplest mute path: stop/start the MicrophoneSource so no
            // frames are pushed into the track. SDK does not yet expose a
            // direct "mute publication" API — see LiveKitTrackPublication.
            if (_micSource == null) return;
            try
            {
                if (muted) _micSource.Stop();
                else _micSource.Start();
            }
            catch (Exception ex)
            {
                TelemetryLogger.Error("LiveKitBinding", ex);
            }
#endif
        }

        public void Disconnect()
        {
#if FLOWDOT_LIVEKIT
            try
            {
                if (_micSource != null) _micSource.Stop();
            }
            catch (Exception ex)
            {
                TelemetryLogger.Warn("LiveKitBinding", $"mic stop ignored: {ex.Message}");
            }
            CleanupRoom();
#endif
        }

        // Called by CallView.AppendTranscript. Bumps a per-second counter
        // logged in the binding-tick so we can correlate transcript chunk
        // arrival rate with native memory growth. Public so CallView can
        // call it without an #if guard at every call site; the body is
        // gated so the no-LiveKit compile sees a no-op.
        public void RecordTranscriptChunk()
        {
#if FLOWDOT_LIVEKIT
            Interlocked.Increment(ref _transcriptChunkCount);
#endif
        }

#if FLOWDOT_LIVEKIT
        IEnumerator ConsumeTranscriptStream(TextStreamReader reader, string participantIdentity)
        {
            // Read the entire stream then forward as a single transcript
            // segment. The Agents framework typically opens one stream per
            // final segment so this is one final line per call; if interim
            // partials are sent, each gets its own bubble.
            TextStreamReader.ReadAllInstruction read;
            try
            {
                read = reader.ReadAll();
            }
            catch (Exception ex)
            {
                TelemetryLogger.Warn("LiveKitBinding",
                    $"ReadAll threw: {ex.GetType().Name}: {ex.Message}");
                yield break;
            }
            yield return read;
            string text = read.Text;
            if (string.IsNullOrEmpty(text)) yield break;

            // role = "user" if it's our local participant's identity, else "assistant".
            string role = "assistant";
            try
            {
                var localId = _room?.LocalParticipant?.Identity;
                if (!string.IsNullOrEmpty(localId)
                    && string.Equals(localId, participantIdentity, StringComparison.Ordinal))
                {
                    role = "user";
                }
            }
            catch { /* identity lookup best-effort */ }

            try { _onTranscript?.Invoke(role, text); }
            catch (Exception ex) { TelemetryLogger.Error("LiveKitBinding", ex); }
        }

        void OnDataReceived(byte[] data, Participant participant, DataPacketKind kind, string topic)
        {
            try
            {
                Interlocked.Increment(ref _dataChannelEventCount);
                if (data == null || data.Length == 0) return;
                string json = Encoding.UTF8.GetString(data);
                _onIncomingFrame?.Invoke(json);
            }
            catch (Exception ex)
            {
                TelemetryLogger.Error("LiveKitBinding", ex);
            }
        }

        // Fires for EVERY publication the agent advertises, regardless of
        // AutoSubscribe. This is where we whitelist: only KindAudio gets
        // a SetSubscribed(true), so the SDK never allocates decode
        // buffers for video / data / unknown kinds.
        void OnTrackPublished(RemoteTrackPublication pub, RemoteParticipant participant)
        {
            try
            {
                // Include the live-stream count in the log so a re-publish
                // mid-call is unmistakable in the trace — if the agent
                // worker re-publishes its audio track between turns we
                // would see streams climb 1 → 2 → 3 here, which would
                // explain a multiplied audio-decode pipeline.
                TelemetryLogger.Info("LiveKitBinding",
                    $"OnTrackPublished sid={pub?.Sid} kind={pub?.Kind} mime={pub?.MimeType} source={pub?.Source} participant={participant?.Identity} streamsBefore={_remoteAudioStreams.Count}");
                if (pub == null) return;
                if (pub.Kind == TrackKind.KindAudio)
                {
                    pub.SetSubscribed(true);
                }
                else
                {
                    // Explicit no-op for non-audio. Leaving Subscribed
                    // false means the FFI never starts a decode pipeline
                    // for this publication.
                    TelemetryLogger.Info("LiveKitBinding",
                        $"Skipping non-audio publication {pub.Sid} (kind={pub.Kind})");
                }
            }
            catch (Exception ex) { TelemetryLogger.Error("LiveKitBinding", ex); }
        }

        // Fires when a remote participant unpublishes a track. Symmetric
        // to OnTrackPublished — purely diagnostic so the trace shows
        // republish patterns, if any. We don't dispose the AudioStream
        // here because TrackUnpublished arrives BEFORE the SDK marks the
        // track invalid; CleanupRoom handles the actual disposal at room
        // teardown.
        void OnTrackUnpublished(RemoteTrackPublication pub, RemoteParticipant participant)
        {
            try
            {
                TelemetryLogger.Info("LiveKitBinding",
                    $"OnTrackUnpublished sid={pub?.Sid} kind={pub?.Kind} participant={participant?.Identity} streamsBefore={_remoteAudioStreams.Count}");
            }
            catch (Exception ex) { TelemetryLogger.Error("LiveKitBinding", ex); }
        }

        void OnTrackSubscribed(IRemoteTrack track, RemoteTrackPublication pub, RemoteParticipant participant)
        {
            // With AutoSubscribe=false + audio-only whitelist in
            // OnTrackPublished, this should only fire for audio. Defensive
            // guard kept anyway in case a future agent worker changes the
            // mix.
            if (!(track is RemoteAudioTrack audioTrack))
            {
                TelemetryLogger.Warn("LiveKitBinding",
                    $"Unexpected non-audio TrackSubscribed (sid={pub?.Sid} kind={pub?.Kind}) — unsubscribing");
                try { pub?.SetSubscribed(false); }
                catch (Exception ex) { TelemetryLogger.Warn("LiveKitBinding", $"defensive unsub: {ex.Message}"); }
                return;
            }
            try
            {
                var go = new GameObject($"remote_audio_{audioTrack.Sid}");
                go.transform.SetParent(transform, false);
                var src = go.AddComponent<AudioSource>();
                src.spatialBlend = 0f; // 2D — voice should not pan with head
                var stream = new AudioStream(audioTrack, src);
                _remoteAudioStreams.Add(stream);
                _remoteAudioGos.Add(go);
                TelemetryLogger.Info("LiveKitBinding", $"Remote audio subscribed: {audioTrack.Sid}");
            }
            catch (Exception ex)
            {
                TelemetryLogger.Error("LiveKitBinding", ex);
            }
        }

        void OnRoomDisconnected(Room room)
        {
            _isConnected = false;
            try { _onDisconnected?.Invoke(); }
            catch (Exception ex) { TelemetryLogger.Error("LiveKitBinding", ex); }
        }


        void CleanupRoom()
        {
            try
            {
                if (_room != null)
                {
                    _room.DataReceived -= OnDataReceived;
                    _room.TrackPublished -= OnTrackPublished;
                    _room.TrackUnpublished -= OnTrackUnpublished;
                    _room.TrackSubscribed -= OnTrackSubscribed;
                    _room.Disconnected -= OnRoomDisconnected;
                    // Symmetric to the RegisterTextStreamHandler above.
                    // Without this the SDK keeps the handler entry in
                    // _streamHandlers across calls; on a fresh Connect()
                    // we'd register a duplicate and the dispatch path
                    // would call our handler twice per agent stream.
                    try { _room.UnregisterTextStreamHandler("lk.transcription"); }
                    catch (Exception ex) { TelemetryLogger.Warn("LiveKitBinding", $"unregister text stream handler: {ex.Message}"); }
                    if (_isConnected)
                    {
                        try { _room.Disconnect(); }
                        catch (Exception ex) { TelemetryLogger.Warn("LiveKitBinding", $"room disconnect: {ex.Message}"); }
                    }
                }
            }
            finally
            {
                _isConnected = false;
                // Dispose each AudioStream BEFORE destroying its host
                // GameObject so the FFI handle, resampler, ring buffer,
                // and AudioProbe all release cleanly (see AudioStream
                // .Dispose(true) — it stops the AudioSource and removes
                // the AudioProbe + static event subscriptions).
                foreach (var s in _remoteAudioStreams)
                {
                    try { s?.Dispose(); }
                    catch (Exception ex) { TelemetryLogger.Warn("LiveKitBinding", $"AudioStream dispose: {ex.Message}"); }
                }
                _remoteAudioStreams.Clear();
                foreach (var go in _remoteAudioGos)
                {
                    if (go != null) Destroy(go);
                }
                _remoteAudioGos.Clear();
                if (_micGo != null) Destroy(_micGo);
                _micGo = null;
                _micSource = null;
                _micTrack = null;
                _room = null;

                // Stop the memory watchdog AFTER the room is torn down so
                // we capture any final allocation spike during cleanup.
                if (_memWatch != null)
                {
                    _memWatch.OnLowMemory -= HandleLowMemoryDisconnect;
                    _memWatch.StopPolling();
                }
            }
        }

        // 1-Hz binding-tick. Fires while connected; emits the live
        // AudioStream / GameObject counts, public-API event rates since
        // the last tick (DataReceived calls and AppendTranscript chunks),
        // and the Mono-vs-native memory split. The diagnostic the
        // previous 11 crash traces lacked: they had no signal between
        // CallView's 5-second mem-pressure logs. With this we have a
        // 1-Hz signal that distinguishes a C# heap leak (mono climbs)
        // from a native FFI plugin leak (nativeAlloc climbs while mono
        // is flat — the 256 MB-mmap-every-1.3 s signature in the
        // watchdog trace strongly implies the latter).
        void Update()
        {
            if (!_isConnected) return;
            if (Time.unscaledTime < _nextBindingTickAt) return;
            _nextBindingTickAt = Time.unscaledTime + 1f;

            long dataMsgs = Interlocked.Exchange(ref _dataChannelEventCount, 0);
            long chunks = Interlocked.Exchange(ref _transcriptChunkCount, 0);
            // Mono GC heap (managed) and Unity native allocator. Diverging
            // values during the leak window pinpoint where the growth is:
            // mono climbing → C# heap leak; native climbing while mono flat
            // → FFI / native plugin leak (the latter matches the 256 MB
            // anonymous mmap signature in MemoryWatchdog's trace).
            long monoMB = GC.GetTotalMemory(false) / (1024 * 1024);
            long nativeAllocMB = UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong() / (1024 * 1024);
            long nativeReservedMB = UnityEngine.Profiling.Profiler.GetTotalReservedMemoryLong() / (1024 * 1024);
            TelemetryLogger.Info("LiveKitBinding",
                $"binding-tick streams={_remoteAudioStreams.Count} gos={_remoteAudioGos.Count} " +
                $"connected={_isConnected} micActive={(_micSource != null)} " +
                $"dataMsgs/s={dataMsgs} transcriptChunks/s={chunks} " +
                $"mono={monoMB}MB nativeAlloc={nativeAllocMB}MB nativeReserved={nativeReservedMB}MB");
        }

        // Application.lowMemory backstop — fires when the OS signals memory
        // pressure. Queued onto Unity's main thread by the watchdog.
        void HandleLowMemoryDisconnect()
        {
            if (!_isConnected) return;
            TelemetryLogger.Warn("LiveKitBinding", "Application.lowMemory — defensive disconnect");
            try { OnPausedDuringCall?.Invoke(); }
            catch (Exception ex) { TelemetryLogger.Warn("LiveKitBinding", $"OnPausedDuringCall handler threw: {ex.Message}"); }
            Disconnect();
        }
#endif

        void OnDestroy()
        {
            Disconnect();
        }

        // Quest activity pauses for Guardian boundary, headset doff, and
        // system overlays. The LiveKit FFI keeps decoding audio while paused
        // but Unity's audio thread is parked → AudioStream native buffers
        // grow at ~750 MB/s until lowmemorykiller SIGKILL. End-on-pause is
        // the only safe path on this stack (no SDK-level backpressure to
        // throttle the decoder). Resume requires a fresh Call tap — mirrors
        // mobile where the iOS audio session tears down on background.
        void OnApplicationPause(bool paused)
        {
            HandlePauseOrFocusLoss(paused, "OnApplicationPause");
        }

        // Quest fires OnApplicationFocus(false) when a system overlay covers
        // the app (Guardian boundary, system menu, notifications) — on
        // observed device traces this happens 15+ s BEFORE OnApplicationPause.
        // During that window the FFI keeps queuing protobuf events into
        // UnitySynchronizationContext while Unity's main thread services
        // suddenly-busier work, and native memory crosses lowmemorykiller's
        // threshold long before pause ever fires. Reference: device-log trace
        // 2026-05-02 13:55:02 InterstitialManager → 13:55:17 nativeOnActivityPaused —
        // memory exploded 13:54:55 → kill 13:55:24, the pause hook arrived too late.
        void OnApplicationFocus(bool hasFocus)
        {
            HandlePauseOrFocusLoss(!hasFocus, "OnApplicationFocus");
        }

        void HandlePauseOrFocusLoss(bool interrupted, string source)
        {
#if FLOWDOT_LIVEKIT
            if (!interrupted) return;
            long monoMB = GC.GetTotalMemory(false) / (1024 * 1024);
            long nativeMB = UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong() / (1024 * 1024);
            TelemetryLogger.Info("LiveKitBinding",
                $"{source} interrupted — connected={_isConnected} mono={monoMB}MB nativeAlloc={nativeMB}MB");
            if (!_isConnected) return;
            TelemetryLogger.Info("LiveKitBinding", $"{source} fired while connected — disconnecting room");
            try { OnPausedDuringCall?.Invoke(); }
            catch (Exception ex) { TelemetryLogger.Warn("LiveKitBinding", $"OnPausedDuringCall handler threw: {ex.Message}"); }
            Disconnect();
#endif
        }
    }
}
