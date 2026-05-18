using FlowDot.VR.Services;
using NUnit.Framework;
using UnityEngine;

namespace FlowDot.VR.Tests
{
    /// <summary>
    /// Pure-CPU tests for the wire-format glue: NormalizeListJson handles
    /// both Hub list-response shapes, FromDto coerces id and parses the
    /// stringified llm_temperature decimal Laravel emits.
    /// </summary>
    public class AgentCharacterApiTests
    {
        [Test]
        public void NormalizeListJson_PassesThroughWrappedItems()
        {
            string raw = "{\"success\":true,\"data\":{\"items\":[{\"id\":1,\"name\":\"A\"}]}}";
            string result = AgentCharacterApi.NormalizeListJson(raw);
            Assert.AreEqual(raw, result, "Already-wrapped responses must round-trip unchanged");
        }

        [Test]
        public void NormalizeListJson_WrapsBareDataArray()
        {
            string raw = "{\"success\":true,\"data\":[{\"id\":1,\"name\":\"A\"}]}";
            string result = AgentCharacterApi.NormalizeListJson(raw);
            StringAssert.Contains("\"data\":{\"items\":[{\"id\":1,\"name\":\"A\"}]}", result);
        }

        [Test]
        public void NormalizeListJson_HandlesEmptyArray()
        {
            string raw = "{\"success\":true,\"data\":[]}";
            string result = AgentCharacterApi.NormalizeListJson(raw);
            StringAssert.Contains("\"data\":{\"items\":[]}", result);
        }

        [Test]
        public void NormalizeListJson_NullReturnsNull()
        {
            Assert.IsNull(AgentCharacterApi.NormalizeListJson(null));
        }

        [Test]
        public void NormalizeListJson_HandlesNestedArrayInsideObjectStrings()
        {
            // A name field containing a literal "[" must NOT confuse the
            // bracket counter. The data field is still a wrapped object so
            // it should pass through untouched.
            string raw = "{\"data\":{\"items\":[{\"name\":\"contains [bracket]\"}]}}";
            string result = AgentCharacterApi.NormalizeListJson(raw);
            Assert.AreEqual(raw, result);
        }

        [Test]
        public void FromDto_CoercesIntIdToString()
        {
            var dto = new AgentCharacterDto { id = 42, name = "Sam" };
            var c = AgentCharacter.FromDto(dto);
            Assert.AreEqual("42", c.Id);
        }

        [Test]
        public void FromDto_ParsesDecimalTemperatureString()
        {
            var dto = new AgentCharacterDto { id = 1, name = "X", llm_temperature = "0.7" };
            var c = AgentCharacter.FromDto(dto);
            Assert.IsTrue(c.LlmTemperature.HasValue);
            Assert.AreEqual(0.7f, c.LlmTemperature.Value, 0.0001f);
        }

        [Test]
        public void FromDto_TempStaysNullWhenAbsent()
        {
            var dto = new AgentCharacterDto { id = 1, name = "X" };
            var c = AgentCharacter.FromDto(dto);
            Assert.IsFalse(c.LlmTemperature.HasValue);
        }

        [Test]
        public void FromDto_NullDtoReturnsNull()
        {
            Assert.IsNull(AgentCharacter.FromDto(null));
        }
    }
}
