using System.Collections.Generic;
using FlowDot.VR.Services;

namespace FlowDot.VR.LiveKit
{
    /// <summary>
    /// Client-side mirror of the Hub's voice-config validator
    /// (CALLING.md §10 "Character schema (voice-required fields)").
    /// Saves a network round-trip when a character is obviously missing
    /// fields — surface "Finish voice setup" with the missing list before
    /// posting to /hub/livekit-token.
    ///
    /// The Hub will still re-validate and 422 with its own list; we treat
    /// this as a UX optimization, not a security boundary.
    /// </summary>
    public static class CharacterVoiceConfigCheck
    {
        /// <summary>Names of fields that must be non-null/non-empty for a
        /// character to be voice-eligible. Mirrors mobile's required-fields
        /// list 1-for-1.</summary>
        public static readonly string[] RequiredFields = new[]
        {
            "voice_provider",
            "voice_id",
            "tts_model",
            "stt_provider",
            "stt_model",
            "llm_provider",
            "llm_model",
            "personality_prompt",
        };

        public readonly struct Result
        {
            public readonly bool IsComplete;
            public readonly string[] Missing;
            public Result(bool ok, string[] missing) { IsComplete = ok; Missing = missing; }
        }

        public static Result Check(AgentCharacter c)
        {
            var missing = new List<string>();
            if (c == null)
            {
                foreach (var f in RequiredFields) missing.Add(f);
                return new Result(false, missing.ToArray());
            }

            if (string.IsNullOrEmpty(c.VoiceProvider))     missing.Add("voice_provider");
            if (string.IsNullOrEmpty(c.VoiceId))           missing.Add("voice_id");
            if (string.IsNullOrEmpty(c.TtsModel))          missing.Add("tts_model");
            if (string.IsNullOrEmpty(c.SttProvider))       missing.Add("stt_provider");
            if (string.IsNullOrEmpty(c.SttModel))          missing.Add("stt_model");
            if (string.IsNullOrEmpty(c.LlmProvider))       missing.Add("llm_provider");
            if (string.IsNullOrEmpty(c.LlmModel))          missing.Add("llm_model");
            if (string.IsNullOrEmpty(c.PersonalityPrompt)) missing.Add("personality_prompt");

            return new Result(missing.Count == 0, missing.ToArray());
        }
    }
}
