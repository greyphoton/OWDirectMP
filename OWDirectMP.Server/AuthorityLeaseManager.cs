using System.Collections.Concurrent;
using OWDirectMP.Shared;

namespace OWDirectMP.Server;

public sealed class AuthorityLeaseManager
{
    private readonly Func<IEnumerable<ClientSession>> _getSessions;
    private readonly Action<byte[], uint?> _broadcast;
    private readonly Action<string> _logger;
    private readonly ConcurrentDictionary<string, uint> _domainAuthorities = new(StringComparer.Ordinal);
    private uint _worldAuthorityPlayerId;

    public uint WorldAuthorityPlayerId => _worldAuthorityPlayerId;

    public AuthorityLeaseManager(Func<IEnumerable<ClientSession>> getSessions, Action<byte[], uint?> broadcast, Action<string> logger)
    {
        _getSessions = getSessions;
        _broadcast = broadcast;
        _logger = logger;
    }

    public void UpdateAuthorities()
    {
        uint newAuthority = 0;
        var joined = _getSessions().Where(s => s.IsJoined).OrderBy(s => s.PlayerId).ToList();

        // Prefer lowest non-bot player, fallback to lowest bot if only bots exist
        var human = joined.FirstOrDefault(s => !s.IsHeadlessBot);
        if (human != null)
        {
            newAuthority = human.PlayerId;
        }
        else if (joined.Count > 0)
        {
            newAuthority = joined[0].PlayerId;
        }

        if (newAuthority != _worldAuthorityPlayerId)
        {
            _worldAuthorityPlayerId = newAuthority;
            _logger($"[Authority] World authority reassigned to Player #{newAuthority}");

            var leasePacket = new AuthorityLeasePacket
            {
                AuthorityPlayerId = newAuthority,
                DomainType = (byte)AuthorityDomain.World,
                TargetId = "World"
            };
            _broadcast(PacketSerializer.SerializeAuthorityLease(leasePacket), null);

            // Reassign default Hazard and Quantum authorities
            if (!_domainAuthorities.ContainsKey("Hazards"))
            {
                SetDomainAuthority((byte)AuthorityDomain.Hazards, "Hazards", newAuthority);
            }
            if (!_domainAuthorities.ContainsKey("Quantum"))
            {
                SetDomainAuthority((byte)AuthorityDomain.Quantum, "Quantum", newAuthority);
            }
        }
    }

    public void SendCurrentAuthoritiesTo(ClientSession session)
    {
        if (_worldAuthorityPlayerId != 0)
        {
            session.EnqueueSend(PacketSerializer.SerializeAuthorityLease(new AuthorityLeasePacket
            {
                AuthorityPlayerId = _worldAuthorityPlayerId,
                DomainType = 0,
                TargetId = "World"
            }));
        }

        foreach (var kvp in _domainAuthorities)
        {
            session.EnqueueSend(PacketSerializer.SerializeAuthorityLease(new AuthorityLeasePacket
            {
                AuthorityPlayerId = kvp.Value,
                DomainType = 1,
                TargetId = kvp.Key
            }));
        }
    }

    public void SetDomainAuthority(byte domainType, string targetId, uint playerId)
    {
        _domainAuthorities[targetId] = playerId;
        var leasePacket = new AuthorityLeasePacket
        {
            AuthorityPlayerId = playerId,
            DomainType = domainType,
            TargetId = targetId
        };
        _broadcast(PacketSerializer.SerializeAuthorityLease(leasePacket), null);
    }
}
