using System;
using System.Collections.Generic;

namespace ChatApp.Model
{

    /// Representerar en sparad chattkonversation på disk
    public class ConversationRecord
    {
        public Guid Id { get; set; } = Guid.NewGuid();


        /// Namnet på den lokala användaren vid konversationen.
        public string MyName { get; set; } = string.Empty;


        /// Namnet på den andra parten i konversationen.
        public string PeerName { get; set; } = string.Empty;


        /// Tidpunkt då konversationen startade.
        public DateTime StartedAt { get; set; }

        /// Tidpunkt då konversationen avslutades.
        public DateTime EndedAt { get; set; }


        /// Alla meddelanden i konversationen.
        public List<ChatMessage> Messages { get; set; } = new();
    }
}
