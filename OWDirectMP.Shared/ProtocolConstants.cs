namespace OWDirectMP.Shared
{
    public static class ProtocolConstants
    {
        public const string ModVersion = "1.4.0";
        public const ushort ProtocolVersion = 4;
        public const int DefaultPort = 7777;
        public const int MaxPacketSize = 262144;
        public const int MaxNameLength = 32;
        public const int MaxChatLength = 256;
        public const int MaxPathLength = 512;
        public const int TickRateHz = 50;
        public const int HeartbeatIntervalMs = 2000;
        public const int ClientTimeoutMs = 12000;
        public const float LoopDurationSeconds = 1320f;
    }
}
