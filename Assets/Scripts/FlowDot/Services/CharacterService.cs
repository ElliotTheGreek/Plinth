using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using FlowDot.VR.Config;

namespace FlowDot.VR.Services
{
    /// <summary>
    /// In-memory cache + selection state for agent characters. Mirrors the
    /// mobile characterStore — same loadAll / select shape, plus events the
    /// VR UI subscribes to.
    ///
    /// Selected-id is persisted to SecureStorage so cold-start restores the
    /// last selection. The id is always stored as a string (the Laravel int
    /// id is coerced at the API boundary) because every consumer compares
    /// with `==` and a numeric/string mismatch would silently drop the
    /// selection — same bug mobile fixed in setSelectedCharacterId.
    /// </summary>
    public class CharacterService
    {
        public event Action<IReadOnlyList<AgentCharacter>> CharactersChanged;
        public event Action<AgentCharacter> SelectionChanged;

        readonly AgentCharacterApi _api;
        readonly List<AgentCharacter> _characters = new List<AgentCharacter>();
        string _selectedId;
        bool _loaded;

        public CharacterService(AgentCharacterApi api)
        {
            _api = api;
            _selectedId = SecureStorage.Get(FlowDotConfig.StoreSelectedCharacterId);
        }

        public IReadOnlyList<AgentCharacter> Characters => _characters;
        public string SelectedId => _selectedId;
        public bool IsLoaded => _loaded;

        public AgentCharacter Selected
        {
            get
            {
                if (string.IsNullOrEmpty(_selectedId)) return null;
                foreach (var c in _characters)
                {
                    if (c.Id == _selectedId) return c;
                }
                return null;
            }
        }

        public async Task LoadAsync(CancellationToken ct = default)
        {
            try
            {
                var list = await _api.ListAsync(ct);
                _characters.Clear();
                _characters.AddRange(list);
                _loaded = true;
                TelemetryLogger.Info("Characters", $"Loaded {list.Count} character(s)");
                CharactersChanged?.Invoke(_characters);

                // If the persisted selection no longer exists in the cache,
                // clear it. This avoids the mobile "Pick a character first"
                // banner showing for a stale selection.
                if (!string.IsNullOrEmpty(_selectedId) && Selected == null)
                {
                    TelemetryLogger.Warn("Characters",
                        $"Persisted selection {_selectedId} no longer exists; clearing");
                    SetSelected(null);
                }
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex)
            {
                TelemetryLogger.Error("Characters", ex);
                throw;
            }
        }

        public void SetSelected(string id)
        {
            string normalized = string.IsNullOrEmpty(id) ? null : id;
            if (_selectedId == normalized) return;
            _selectedId = normalized;
            if (string.IsNullOrEmpty(normalized))
            {
                SecureStorage.Delete(FlowDotConfig.StoreSelectedCharacterId);
            }
            else
            {
                SecureStorage.Set(FlowDotConfig.StoreSelectedCharacterId, normalized);
            }
            TelemetryLogger.Info("Characters", $"Selected {normalized ?? "(none)"}");
            SelectionChanged?.Invoke(Selected);
        }
    }
}
