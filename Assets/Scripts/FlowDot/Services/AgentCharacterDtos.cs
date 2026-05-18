using System;

namespace FlowDot.VR.Services
{
    /// <summary>
    /// Wire DTOs for /hub/agent-characters. Mirrors mobile's
    /// agentCharacterApi.ts. JsonUtility constraints in play:
    ///   - top-level arrays unsupported; we wrap into {"items":[...]} client-side
    ///   - Dictionary unsupported; voice_settings is omitted
    ///   - Decimals come back from Laravel as JSON strings; llm_temperature is
    ///     declared as string and Number()-ed in CharacterService
    /// IDs come from the server as integers but we coerce to string at the
    /// service boundary because every consumer compares with `==` and our
    /// selected-id storage holds a string.
    /// </summary>
    [Serializable]
    public class AgentCharacterDto
    {
        public int id;
        public string name;
        public string avatar;
        public string llm_provider;
        public string llm_model;
        public string llm_temperature;
        public string voice_provider;
        public string voice_id;
        public string voice_name;
        public string tts_model;
        public string stt_provider;
        public string stt_model;
        public string personality_prompt;
    }

    /// <summary>
    /// Plain-old-data shape consumers in C#-land use. JsonUtility never sees
    /// this — only the Dto above touches the wire.
    /// </summary>
    public class AgentCharacter
    {
        public string Id;
        public string Name;
        public string Avatar;
        public string LlmProvider;
        public string LlmModel;
        public float? LlmTemperature;
        public string VoiceProvider;
        public string VoiceId;
        public string VoiceName;
        public string TtsModel;
        public string SttProvider;
        public string SttModel;
        public string PersonalityPrompt;

        public static AgentCharacter FromDto(AgentCharacterDto d)
        {
            if (d == null) return null;
            float? temp = null;
            if (!string.IsNullOrEmpty(d.llm_temperature) &&
                float.TryParse(d.llm_temperature,
                    System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture,
                    out var t))
            {
                temp = t;
            }
            return new AgentCharacter
            {
                Id = d.id.ToString(),
                Name = d.name,
                Avatar = d.avatar,
                LlmProvider = d.llm_provider,
                LlmModel = d.llm_model,
                LlmTemperature = temp,
                VoiceProvider = d.voice_provider,
                VoiceId = d.voice_id,
                VoiceName = d.voice_name,
                TtsModel = d.tts_model,
                SttProvider = d.stt_provider,
                SttModel = d.stt_model,
                PersonalityPrompt = d.personality_prompt,
            };
        }
    }

    [Serializable]
    public class AgentCharacterListData
    {
        public AgentCharacterDto[] items;
    }

    [Serializable]
    public class AgentCharacterListResponse
    {
        public bool success;
        public AgentCharacterListData data;
        public string error;
    }

    [Serializable]
    public class AgentCharacterDetailResponse
    {
        public bool success;
        public AgentCharacterDto data;
        public string error;
    }
}
