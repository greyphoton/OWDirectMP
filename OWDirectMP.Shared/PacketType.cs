namespace OWDirectMP.Shared
{
    public enum PacketType : byte
    {
        JoinRequest = 1,
        JoinResponse = 2,
        PlayerJoined = 3,
        PlayerLeft = 4,
        PlayerState = 5,
        ShipState = 6,
        TimeLoopSync = 7,
        ChatMessage = 8,
        Ping = 9,
        Pong = 10,
        Disconnect = 11,
        ShipLogFactRevealed = 12,
        WorldObjectState = 13,
        WorldStateSnapshot = 14,
        ProbeState = 15,
        PlayerAction = 16,
        RaftSync = 17,
        ItemSocketSync = 18,
        PassengerSync = 19,
        GhostSync = 20,
        ReadyState = 21,
        TimeScaleSync = 22,
        WorldHashCheck = 23,
        AuthorityLease = 24,
        ItemCarryState = 25,
        ShipDamageState = 26,
        HazardEvent = 27,
        QuantumState = 28,
        EyePhase = 29,
        AddonCustomMessage = 30
    }
}
