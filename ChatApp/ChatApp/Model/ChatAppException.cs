using System;
using System.Runtime.Serialization;

namespace ChatApp.Model
{

    /// Domain-specific exception

    [Serializable]
    public class ChatAppException : Exception
    {
        public ChatAppException() { }

        public ChatAppException(string message) : base(message) { }

        public ChatAppException(string message, Exception innerException) : base(message, innerException) { }

        #pragma warning disable SYSLIB0051
        protected ChatAppException(SerializationInfo info, StreamingContext context) : base(info, context) { }
        #pragma warning restore SYSLIB0051
    }
}
