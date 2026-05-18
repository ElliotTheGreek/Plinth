using FlowDot.VR.LiveKit;
using FlowDot.VR.Services;
using NUnit.Framework;

namespace FlowDot.VR.Tests
{
    public class CharacterVoiceConfigCheckTests
    {
        static AgentCharacter Complete()
        {
            return new AgentCharacter
            {
                Id = "11",
                Name = "Test Harness",
                VoiceProvider = "fish-audio",
                VoiceId = "802e3bc2",
                TtsModel = "s1",
                SttProvider = "openai",
                SttModel = "whisper-1",
                LlmProvider = "flowdot",
                LlmModel = "redpill/google/gemini-2.5-flash-lite",
                LlmTemperature = 0.7f,
                PersonalityPrompt = "You are a helpful assistant.",
            };
        }

        [Test]
        public void Complete_PassesCheck()
        {
            var r = CharacterVoiceConfigCheck.Check(Complete());
            Assert.IsTrue(r.IsComplete);
            Assert.AreEqual(0, r.Missing.Length);
        }

        [Test]
        public void NullCharacter_FailsAllFields()
        {
            var r = CharacterVoiceConfigCheck.Check(null);
            Assert.IsFalse(r.IsComplete);
            CollectionAssert.AreEquivalent(CharacterVoiceConfigCheck.RequiredFields, r.Missing);
        }

        [Test]
        public void MissingVoiceId_ReportsField()
        {
            var c = Complete();
            c.VoiceId = null;
            var r = CharacterVoiceConfigCheck.Check(c);
            Assert.IsFalse(r.IsComplete);
            CollectionAssert.Contains(r.Missing, "voice_id");
        }

        [Test]
        public void EmptyPrompt_ReportsField()
        {
            var c = Complete();
            c.PersonalityPrompt = "";
            var r = CharacterVoiceConfigCheck.Check(c);
            Assert.IsFalse(r.IsComplete);
            CollectionAssert.Contains(r.Missing, "personality_prompt");
        }

        [Test]
        public void RequiredFields_MatchesMobileList()
        {
            // Frozen against mobile CALLING.md §10. Adding/removing here
            // requires a parallel edit on the Hub validator + mobile.
            CollectionAssert.AreEquivalent(
                new[] {
                    "voice_provider", "voice_id", "tts_model",
                    "stt_provider", "stt_model",
                    "llm_provider", "llm_model",
                    "personality_prompt",
                },
                CharacterVoiceConfigCheck.RequiredFields);
        }
    }
}
