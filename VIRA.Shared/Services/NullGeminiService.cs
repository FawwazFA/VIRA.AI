using System.Collections.Generic;
using System.Threading.Tasks;
using VIRA.Shared.Models;

namespace VIRA.Shared.Services
{
    /// <summary>
    /// Minimal stub implementation of <see cref="IGeminiService"/> used for unit tests.
    /// Returns a low‑confidence AIEnhancedResult without performing any real API calls.
    /// </summary>
    public class NullGeminiService : IGeminiService
    {
        public Task<ChatMessage> SendMessageAsync(string userMessage, List<ChatMessage> conversationHistory)
        {
            // Return a simple ChatMessage containing the userMessage as the assistant's response.
            var response = new ChatMessage
            {
                Content = userMessage,
                Role = ChatMessageRole.Assistant,
                Type = MessageType.Text,
                Timestamp = System.DateTime.Now
            };
            return Task.FromResult(response);
        }

        public Task<bool> TestConnectionAsync()
        {
            // Always report the stub as "connected".
            return Task.FromResult(true);
        }

        public void SetApiKey(string apiKey)
        {
            // No‑op for the stub.
        }
    }
}
