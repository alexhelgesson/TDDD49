
using System.Text.Json;


namespace ChatApp.Model
{
    public static class Protocol
    {
        
        public static readonly JsonSerializerOptions JsonOptopions = new()
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            WriteIndented= false
        };

        
        public static JsonSerializerOptions JsonOptions { get; } = JsonOptopions;
    }
}
