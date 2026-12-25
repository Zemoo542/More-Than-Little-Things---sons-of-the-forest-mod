using System.Collections.Generic;
using Bolt;
using MoreThanLittleThings.Modules;
using RedLoader;
using SonsSdk.Networking;
using TheForest.Utils;
using UdpKit;
using UnityEngine;

namespace MoreThanLittleThings;

internal sealed class SessionSync : Packets.NetEvent
{
    private enum Status : byte { Waiting, Ready, WrongVersion, Missing }

    private const float Timeout = 20f;
    private static readonly System.Version Version = typeof(ModMain).Assembly.GetName().Version!;
    private static readonly int Build = Version.Major << 24 | Version.Minor << 16 | Version.Build << 8 | Version.Revision;
    private readonly Dictionary<uint, (float Time, int Version, ulong Boots)> _reports = new();
    private readonly HashSet<uint> _connected = new();
    private readonly HashSet<ulong> _wearers = new();
    private static float _next;
    private float _hostSeen = -1f;
    private Status _status = Status.Ready;
    private uint _problemPlayer;
    private int _problemVersion;

    public override string Id => "Zemo.MoreThanLittleThings.Session";
    internal static bool Active { get; private set; } = true;
    internal bool Disabled => _status is Status.WrongVersion or Status.Missing;

    internal static void Refresh() => _next = 0f;

    internal void Reset()
    {
        _reports.Clear();
        _connected.Clear();
        _wearers.Clear();
        WornBoots.Clear();
        _hostSeen = -1f;
        _status = Status.Ready;
        Active = true;
        Refresh();
    }

    private void Disable(Status reason, uint player, int version)
    {
        if (Disabled)
        {
            return;
        }

        _status = reason;
        _problemPlayer = player;
        _problemVersion = version;
        Active = false;
        var peer = player == 0 ? "the host" : $"connection {player}";
        var detail = reason == Status.Missing
            ? $"No compatible reply from {peer} for {Timeout}s (mod missing, older protocol or connection lost)"
            : $"Version mismatch on {peer} ({(uint)version >> 24}.{version >> 16 & 255}.{version >> 8 & 255}.{version & 255}, local {Version})";
        RLog.Warning($"[{ModMain.ModName}] {detail}. Disabled for this session. Everyone needs the same version. Return to the title screen to retry.");
    }

    public override void Read(UdpPacket packet, BoltConnection fromConnection)
    {
        if (fromConnection == null || !packet.CanRead(32))
        {
            return;
        }

        var version = packet.ReadInt();
        if (BoltNetwork.isServer)
        {
            var id = fromConnection.ConnectionId;
            if (version != Build)
            {
                Disable(Status.WrongVersion, id, version);
            }
            else if (packet.CanRead(72))
            {
                var timedOut = packet.ReadByte() != 0;
                if (timedOut)
                {
                    Disable(Status.Missing, id, 0);
                }

                _reports[id] = (Time.realtimeSinceStartup, version, packet.ReadULong());
            }

            return;
        }

        if (fromConnection.ConnectionId != BoltNetwork.server?.ConnectionId || Disabled)
        {
            return;
        }

        if (version != Build)
        {
            Disable(Status.WrongVersion, 0, version);
            return;
        }

        if (!packet.CanRead(80))
        {
            return;
        }

        var status = (Status)packet.ReadByte();
        var player = packet.ReadUInt();
        var otherVersion = packet.ReadInt();
        var count = packet.ReadByte();
        if (!packet.CanRead(count * 64))
        {
            return;
        }

        _hostSeen = Time.realtimeSinceStartup;
        if (status is Status.WrongVersion or Status.Missing)
        {
            Disable(status, player, otherVersion);
            return;
        }

        _status = status;
        Active = status == Status.Ready;
        _wearers.Clear();
        for (var i = 0; i < count; i++)
        {
            _wearers.Add(packet.ReadULong());
        }
    }

    internal void Tick()
    {
        var now = Time.realtimeSinceStartup;
        if (ForestBehaviours.BootsOn && !Settings.Forest.Enabled.Value)
        {
            ForestBehaviours.RemoveBoots();
        }

        if (BoltNetwork.isRunning && BoltNetwork.isClient && !BoltNetwork.isServer && _hostSeen < 0f)
        {
            _hostSeen = now;
            Active = false;
            Refresh();
        }

        if (now < _next)
        {
            return;
        }

        _next = now + 1f;
        if (BoltNetwork.isRunning)
        {
            var local = ForestBehaviours.BootsOn ? LocalPlayer.Entity : null;
            var wearing = local != null && local.isAttached ? local.networkId.PackedValue : 0UL;
            if (BoltNetwork.isServer)
            {
                Broadcast(now, wearing);
            }
            else if (BoltNetwork.isClient && BoltNetwork.server != null)
            {
                if (now - _hostSeen >= Timeout)
                {
                    Disable(Status.Missing, 0, 0);
                }

                var report = NewPacket(13, GlobalTargets.OnlyServer);
                report.Packet.WriteInt(Build);
                report.Packet.WriteByte((byte)(_status == Status.Missing ? 1 : 0));
                report.Packet.WriteULong(wearing);
                Send(report);
            }
        }

        if (Active && LocalPlayer.IsInWorld && (ForestBehaviours.BootsOn || _wearers.Count > 0 || WornBoots.Any))
        {
            WornBoots.Update(_wearers);
        }
    }

    private void Broadcast(float now, ulong local)
    {
        _connected.Clear();
        _wearers.Clear();
        if (local != 0)
        {
            _wearers.Add(local);
        }

        var ready = true;
        var clients = BoltNetwork.clients.GetEnumerator();
        var iterator = clients.Cast<Il2CppSystem.Collections.IEnumerator>();
        while (iterator.MoveNext())
        {
            var client = clients.Current;
            var id = client.ConnectionId;
            _connected.Add(id);
            if (!_reports.TryGetValue(id, out var report))
            {
                _reports.Add(id, (now, 0, 0));
                ready = false;
                continue;
            }

            if (now - report.Time >= Timeout)
            {
                Disable(Status.Missing, id, 0);
            }

            ready &= report.Version == Build;
            if (report.Boots != 0)
            {
                var entity = BoltNetwork.FindEntity(new NetworkId(report.Boots));
                if (entity != null && (entity.source?.ConnectionId == id || entity.IsController(client)))
                {
                    _wearers.Add(report.Boots);
                }
            }
        }

        foreach (var id in _reports.Keys)
        {
            if (!_connected.Contains(id))
            {
                _reports.Remove(id);
            }
        }

        if (!Disabled)
        {
            _status = ready ? Status.Ready : Status.Waiting;
            Active = ready;
        }

        if (_connected.Count == 0)
        {
            return;
        }

        var snapshot = NewPacket(14 + 8 * _wearers.Count, GlobalTargets.AllClients);
        snapshot.Packet.WriteInt(Build);
        snapshot.Packet.WriteByte((byte)_status);
        snapshot.Packet.WriteUInt(_problemPlayer);
        snapshot.Packet.WriteInt(_problemVersion);
        snapshot.Packet.WriteByte((byte)_wearers.Count);
        foreach (var id in _wearers)
        {
            snapshot.Packet.WriteULong(id);
        }

        Send(snapshot);
    }
}
