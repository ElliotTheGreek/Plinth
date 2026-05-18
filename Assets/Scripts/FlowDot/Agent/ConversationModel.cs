using System;
using System.Collections.Generic;

namespace FlowDot.VR.Agent
{
    public enum ChatRole { System, User, Assistant }

    [Serializable]
    public class ChatMessage
    {
        public ChatRole role;
        public string content;
        public DateTime utcTimestamp;

        public ChatMessage(ChatRole role, string content)
        {
            this.role = role;
            this.content = content;
            this.utcTimestamp = DateTime.UtcNow;
        }
    }

    /// <summary>
    /// Single-conversation in-memory history. Persistence to /agent/histories
    /// is post-MVP — for now we just keep the current session in RAM.
    /// </summary>
    public class ConversationModel
    {
        readonly List<ChatMessage> _messages = new List<ChatMessage>();
        public IReadOnlyList<ChatMessage> Messages => _messages;
        public event Action<ChatMessage> MessageAdded;

        public void AddUser(string text) => Add(new ChatMessage(ChatRole.User, text));
        public void AddAssistant(string text) => Add(new ChatMessage(ChatRole.Assistant, text));
        public void AddSystem(string text) => Add(new ChatMessage(ChatRole.System, text));

        public void Clear()
        {
            _messages.Clear();
        }

        void Add(ChatMessage msg)
        {
            _messages.Add(msg);
            MessageAdded?.Invoke(msg);
        }
    }

    /// <summary>3 tiers — same set the mobile + web clients use.</summary>
    public enum LlmTier { Simple, Capable, Complex }
}
