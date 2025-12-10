using System;
using System.Text.Json.Serialization;

namespace ChatApp.Model
{

    /// Representerar ett textmeddelande i protokollet och i UI.
    /// Serialiseras som en JSON-rad per meddelande.

    public class ChatMessage
    {

        /// Typfält i protokollet. Används om ni vill utöka med fler meddelandetyper senare.
        public string Type { get; set; } = "message";


        /// Avsändarens namn.
        public string From { get; set; } = string.Empty;

 
        /// Själva textmeddelandet.
        public string Text { get; set; } = string.Empty;

        /// Utskickstid i UTC. Bra för framtida labbar (historik mm.).
        public DateTime SentAt { get; set; } = DateTime.UtcNow;


        /// Används bara i UI för att skilja på egna/andras meddelanden.
        /// Skickas inte över nätverket.
        [JsonIgnore]
        public bool IsMine { get; set; }
    }
}
