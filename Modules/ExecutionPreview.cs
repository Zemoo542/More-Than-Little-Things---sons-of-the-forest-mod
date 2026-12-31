using System;
using System.Collections.Generic;
using System.IO;
using Bolt;
using RedLoader;
using Sons.Ai.Vail;
using SonsSdk.Networking;
using TheForest;
using TheForest.Items.Inventory;
using TheForest.Utils;
using UdpKit;
using UnityEngine;

namespace MoreThanLittleThings.Modules;

internal sealed partial class ExecutionPreview : Packets.NetEvent
{
    private const int Points = 22;
    private const int All = 21;
    private static bool UsesCannibalAppearance(int index) => index is 0 or 1 or 2 or 3 or 7 or 8 or 10 or 11 or 12;
    private static readonly VailActorTypeId[] Enemies = {
        VailActorTypeId.HeavyMale, VailActorTypeId.Greg, VailActorTypeId.Igor, VailActorTypeId.Eddy,
        VailActorTypeId.MrPuffy, VailActorTypeId.Demon, VailActorTypeId.DemonBoss, VailActorTypeId.Brandy,
        VailActorTypeId.Frank, VailActorTypeId.PuffyBossMale, VailActorTypeId.MuddyMale, VailActorTypeId.Elise,
        VailActorTypeId.Carl, VailActorTypeId.Holey, VailActorTypeId.John2, VailActorTypeId.Fingers,
        VailActorTypeId.Twins, VailActorTypeId.Armsy, VailActorTypeId.CreepyVirginia, VailActorTypeId.Legsy
    };
    private static readonly string[] Titles = {
        "Heavy - forced to knees", "Greg - effigy stake", "Igor - antler charge", "Eddy - spear lift",
        "Puffy - arm drag and overhead smash", "Demon - shriek and drag", "Demon boss - swat and crush", "Brandy - punches and knee",
        "Frank - burning bottle", "Puffton - kitchen knife", "Muddy - pounce and choke", "Elise - flying kick, pin and claw flurry",
        "Carl - low kick and knockout", "Holey - charge and crush", "John 2 - lift and slam",
        "Fingers - dropkick and pound", "Twins - ankle drag", "Armsy - sweep, pin and hammer blows",
        "Creepy Virginia - ankle spin and vault", "Legsy - ankle snare and overhead slam"
    };
    private sealed record Clip(int Frames, int Rate, Vector3[] Enemy, Vector3[] Player);
    private readonly Dictionary<ulong, Playback> _plays = new();
    private readonly List<ulong> _ended = new();
    private Clip[]? _clips;
    private int _last = 1;
    private int _pending;
    private bool _pendingLive;
    private bool _third = true;
    public override string Id => "Zemo.MoreThanLittleThings.Preview2";
    private static float Now => BoltNetwork.isRunning ? BoltNetwork.serverTime : Time.time;

    private Clip[] Load()
    {
        using var stream = typeof(ModMain).Assembly.GetManifestResourceStream("MoreThanLittleThings.Executions")!;
        using var input = new BinaryReader(stream);
        if (input.ReadUInt32() != 0x314c544d)
        {
            throw new InvalidDataException("Invalid execution data.");
        }

        var clips = new Clip[Enemies.Length];
        for (var i = 0; i < clips.Length; i++)
        {
            var frames = input.ReadInt32();
            var rate = input.ReadInt32();
            Vector3[] ReadTrack()
            {
                var data = new Vector3[Points * frames];
                for (var j = 0; j < data.Length; j++)
                {
                    data[j] = new Vector3(input.ReadSingle(), input.ReadSingle(), input.ReadSingle());
                }
                return data;
            }
            clips[i] = new Clip(frames, rate, i<13 ? ReadTrack() : Array.Empty<Vector3>(), ReadTrack());
        }
        var count = input.ReadInt32();
        var rateKick = input.ReadInt32();
        _kick = new Clip(count, rateKick, Array.Empty<Vector3>(), new Vector3[Points * count]);
        for (var j = 0; j < _kick.Player.Length; j++)
        {
            _kick.Player[j] = new Vector3(input.ReadSingle(), input.ReadSingle(), input.ReadSingle());
        }
        return clips;
    }

    private float _nextScan;
    private int _scans;

    private static void InspectActors(string phase)
    {
        try
        {
            ReadActors(phase);
        }
        catch (Exception error)
        {
            RLog.Warning($"[MoreThanLittleThings] Could not inspect live enemy state: {error.Message}");
        }
    }

    private static void ReadActors(string phase)
    {
        var world=VailWorldSimulation._instance;
        var manager=VailActorManager._instance;
        if (world==null || manager==null || LocalPlayer.Transform==null) return;
        var origin=LocalPlayer.Transform.position;
        var count=0;
        RLog.Msg($"[MoreThanLittleThings] AI {phase} paused={world._aiPaused} ghost={VailActorManager.GhostPlayer} manager={manager.enabled} ticks={manager._framesBetweenFullTicks} timeScale={Time.timeScale:F2} server={BoltNetwork.isServerOrNotRunning}");
        foreach (var actor in GameTools.ActiveActors())
        {
            if (actor==null || actor.ClassId is not (VailActorClassId.Cannibal or VailActorClassId.Creepy) || actor.IsDead()) continue;
            var pos=actor.transform.position;
            if ((pos-origin).sqrMagnitude>2500) continue;
            var animator=actor.GetAnimator();
            var motion="inactive";
            if (animator!=null && animator.isInitialized && animator.layerCount>0)
            {
                var state=animator.GetCurrentAnimatorStateInfo(0);
                motion=$"{state.fullPathHash}@{state.normalizedTime:F2} speed={animator.speed:F2} enabled={animator.enabled}";
            }
            RLog.Msg($"[MoreThanLittleThings] AI {actor.TypeId} #{actor.GetInstanceID()} at {pos} AI={actor.enabled} state={actor._currentState?._name} thought={actor._activeThought?._thoughtMessage} stuck={actor._timeMovementStuck:F2} anim={motion}");
            if (++count==8) break;
        }
        if (count==0) RLog.Msg("[MoreThanLittleThings] No live cannibals or mutants within 50 metres.");
    }

    internal void Command(string args)
    {
        if (_lethal!=null) return;
        var words = (args ?? "").ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var key = words.Length == 0 ? "list" : words[0];
        var live=key=="live" || key=="rescue" && words.Length>1 && words[1]=="live";
        if (live)
        {
            var rescue=key=="rescue";
            var arg=rescue ? 2 : 1;
            if (BoltNetwork.isRunning || words.Length<=arg || !int.TryParse(words[arg],out var numberLive) ||
                numberLive<1 || numberLive>Enemies.Length)
            {
                RLog.Msg("Solo only. execution live <1-20> <1p/3p> or execution rescue live <1-20>. Spawns a real enemy.");
                return;
            }
            words=rescue ? new[]{"rescue",words[arg]} : words[1..];
            key=words[0];
            RLog.Msg("Live test. The enemy remains in the world afterward.");
        }
        if (key=="ai")
        {
            if (!LocalPlayer.IsInWorld) return;
            _scans=3;
            _nextScan=Time.time;
            RLog.Msg("Close the console for a six-second check of nearby enemies.");
            return;
        }
        if (key == "stop")
        {
            _pending = 0;
            End(Training);
            foreach (var (id, play) in _plays)
            {
                if (play.Local)
                {
                    End(id);
                    if (BoltNetwork.isRunning && SessionSync.Active)
                    {
                        Publish(id, 0, Now);
                    }
                    break;
                }
            }
            return;
        }

        if (key == "rescue")
        {
            if (BoltNetwork.isRunning || !SessionSync.Active || !LocalPlayer.IsInWorld || words.Length > 2 || words.Length == 2 &&
                (!int.TryParse(words[1], out var n) || n < 1 || n > Enemies.Length))
            {
                RLog.Msg("Use execution rescue <1-20> in a solo world.");
                return;
            }
            _pendingLive=live;
            _pending = -(words.Length == 1 ? 1 : int.Parse(words[1]));
            RLog.Msg($"Close the console and aim at the attacker. {Hint(-_pending-1)}.");
            return;
        }
        const string help = "execution <1-20/next/all> <1p/3p> | execution [rescue] live <1-20> | execution rescue <1-20> | execution stop | execution ai";
        if (key == "list")
        {
            RLog.Msg(help);
            for (var i = 0; i < Titles.Length; i++)
            {
                RLog.Msg($"{i + 1} - {Titles[i]}");
            }
            return;
        }

        var index = key switch {
            "next" => _last % Titles.Length + 1,
            "all" => All,
            "1p" or "3p" => _last,
            _ => int.TryParse(key, out var number) ? number : -1
        };
        var view = words.Length > 1 ? words[1] : key is "1p" or "3p" ? key : _third ? "3p" : "1p";
        if (index < 1 || (index >= All && key != "all") || words.Length > 2 || view is not ("1p" or "3p"))
        {
            RLog.Msg(help);
            return;
        }

        if (!SessionSync.Active || !LocalPlayer.IsInWorld || LocalPlayer.Animator == null)
        {
            RLog.Msg("Load into a world with More Than Little Things enabled first.");
            return;
        }

        _pendingLive=live;
        _pending = index;
        _third = view == "3p";
        RLog.Msg($"Execution preview - {(index == All ? "all clips" : Titles[index - 1])} ({view}). Close the console to play.");
    }

    internal void Update()
    {
        ExecutionEffects.UpdateDrops();
        if (_scans>0 && Time.time>=_nextScan && LocalPlayer.IsInWorld && DebugConsole.GetInstance()?._showConsole!=true)
        {
            _nextScan=Time.time+3;
            InspectActors($"sample {4-_scans}");
            _scans--;
        }
        if (_plays.Count == 0 && _pending == 0)
        {
            return;
        }
        foreach (var play in _plays.Values)
        {
            play.Restore();
        }
        foreach (var (playerId,play) in _plays)
        {
            if (!play.Local) continue;
            var wasFailed=play.Failed;
            var at=Now;
            if (play.Mash(at) && BoltNetwork.isRunning) Publish(playerId,CounterCode,at);
            else if (!wasFailed && play.Failed && BoltNetwork.isRunning) Publish(playerId,FailureCode,at);
        }
        CheckRescue();
        if (_pending == 0)
        {
            return;
        }

        var console = DebugConsole.GetInstance();
        if (console != null && console._showConsole)
        {
            return;
        }
        var index = _pending;
        _pending = 0;
        if (!Ready() || (BoltNetwork.isRunning && (LocalPlayer.Entity == null || !LocalPlayer.Entity.isAttached)))
        {
            RLog.Msg("Execution preview needs a player in the world. Close inventory first.");
            return;
        }

        var id = BoltNetwork.isRunning ? LocalPlayer.Entity.networkId.PackedValue : 0UL;
        var start = Now + .65f;
        End(Training);
        VailActor? enemy=null;
        if (_pendingLive)
        {
            _pendingLive=false;
            if (BoltNetwork.isRunning) return;
            var forward=Vector3.ProjectOnPlane(LocalPlayer.MainCamTr.forward,Vector3.up).normalized;
            var at=LocalPlayer.Transform.position+forward*(System.Math.Abs(index)==16 ? 5.5f : System.Math.Abs(index)==13 ? 2.37f : index<0 ? 3.4f : 1.85f);
            if (!Physics.Raycast(at+Vector3.up*1.7f,Vector3.down,out var floor,3.5f,Construction.Utils.Layers.GroundMask,QueryTriggerInteraction.Ignore)) return;
            var slot=System.Math.Abs(index)-1;
            enemy=SonsSdk.ActorTools.Spawn(Enemies[slot],floor.point,UsesCannibalAppearance(slot) ? -1 : 0);
            if (enemy==null)
            {
                RLog.Warning("Live execution could not spawn the selected actor.");
                return;
            }
        }
        if (index < 0 && !BoltNetwork.isRunning)
        {
            End(0);
            Begin(Training, -index, start, false,enemy);
            return;
        }
        if (index < 0 || IsKicker(LocalPlayer.Animator.transform))
        {
            return;
        }
        if (Begin(id, index, start, true,enemy,true) && BoltNetwork.isRunning)
        {
            Publish(id, index+(_plays[id].DefenseEnabled ? 32 : 0), start);
        }
    }

    private static bool Ready() => SessionSync.Active && LocalPlayer.IsInWorld && LocalPlayer.Animator != null &&
        LocalPlayer.MainCamTr != null && LocalPlayer.Inventory != null && LocalPlayer.Inventory.CurrentView == PlayerInventory.PlayerViews.World;

    private void Publish(ulong id, int index, float start)
    {
        var msg = NewPacket(13, BoltNetwork.isServer ? GlobalTargets.AllClients : GlobalTargets.OnlyServer);
        msg.Packet.WriteULong(id);
        msg.Packet.WriteByte((byte)index);
        msg.Packet.WriteFloat(start);
        Send(msg);
    }

    public override void Read(UdpPacket packet, BoltConnection fromConnection)
    {
        if (!SessionSync.Active || !LocalPlayer.IsInWorld || fromConnection == null || !packet.CanRead(104))
        {
            return;
        }

        var id = packet.ReadULong();
        var wireIndex = packet.ReadByte();
        var defense=wireIndex>32 && wireIndex<=32+All;
        var index=defense ? wireIndex-32 : wireIndex;
        var start = packet.ReadFloat();
        if (index == RescueCode && packet.CanRead(104) && LocalPlayer.Animator != null)
        {
            ReceiveKick(id, start, packet.ReadULong(), packet.ReadFloat(), (Rescue)packet.ReadByte(), fromConnection);
            return;
        }
        if (id == 0 || index > All && index!=CounterCode && index!=FailureCode && index!=CombatCode || !float.IsFinite(start) || Mathf.Abs(start - Now) > 3f)
        {
            return;
        }

        var entity = BoltNetwork.FindEntity(new NetworkId(id));
        if (entity == null || entity == LocalPlayer.Entity || entity.transform.Find("PlayerAnimator") is not { } root || IsKicker(root))
        {
            return;
        }
        if (BoltNetwork.isServer)
        {
            if (entity.source?.ConnectionId != fromConnection.ConnectionId && !entity.IsController(fromConnection))
            {
                return;
            }
        }
        else if (fromConnection.ConnectionId != BoltNetwork.server?.ConnectionId)
        {
            return;
        }

        if (index==FailureCode)
        {
            if (_plays.TryGetValue(id,out var failed) && failed.Miss(start) && BoltNetwork.isServer)
                Publish(id,wireIndex,start);
            return;
        }
        if (index==CounterCode)
        {
            if (_plays.TryGetValue(id,out var victim) && victim.TryEscape(start) && BoltNetwork.isServer)
                Publish(id,wireIndex,start);
            return;
        }
        if (_plays.TryGetValue(id,out var playing) && playing.Live) return;
        if (index==CombatCode)
        {
            if (packet.CanRead(72)) ReceiveCombat(id,start,packet.ReadByte(),packet.ReadULong(),root);
            return;
        }
        if (BoltNetwork.isServer) Publish(id,wireIndex,start);
        if (index == 0)
        {
            End(id);
        }
        else
        {
            Begin(id, index, start, false,defense:defense);
        }
    }

    private bool Begin(ulong id, int index, float start, bool local, VailActor? enemy=null,bool test=false,bool? defense=null)
    {
        if (enemy!=null && HeldActors.Contains(enemy.GetInstanceID())) return false;
        if (enemy!=null && IsArcher(enemy))
        {
            RLog.Msg($"[MoreThanLittleThings] Skipped execution for archer {enemy._worldSimUniqueId}.");
            return false;
        }
        End(id);
        Playback? play=null;
        try
        {
            _clips ??= Load();
            var root = local || id == Training ? LocalPlayer.Animator.transform : BoltNetwork.FindEntity(new NetworkId(id)).transform.Find("PlayerAnimator");
            var rig = ExecutionRig.Bind(root);
            if (rig == null)
            {
                RLog.Warning("[MoreThanLittleThings] Execution preview could not map the player skeleton.");
                return false;
            }

            play = new Playback(root, rig, local, (test || enemy==null) && _third, index, start) { DefenseEnabled=id!=Training && (defense ?? Settings.ExecutionEscape.Value) };
            if (local && play.DefenseEnabled)
            {
                if (index==All || play.Timed)
                {
                    _dial??=DrawDial(false);
                    _needle??=DrawDial(true);
                }
                if (index==All || !play.Timed)
                {
                    _mouseRing??=MouseRing();
                    _mashStrip??=MashStrip();
                }
            }
            if (enemy!=null) play.Capture(enemy);
            if (test && enemy!=null && local) play.LockPlayer();
            if (id==Training) play.Train();
            _plays.Add(id, play);
            return true;
        }
        catch (Exception error)
        {
            play?.Dispose();
            RLog.Error($"[MoreThanLittleThings] Could not load execution preview: {error}");
            return false;
        }
    }

    internal void LateUpdate()
    {
        ExecutionEffects.RetrieveClubs();
        if (_plays.Count == 0)
        {
            return;
        }
        if (!SessionSync.Active || !LocalPlayer.IsInWorld || LocalPlayer.Animator==null || LocalPlayer.MainCamTr==null)
        {
            if (LocalPlayer.IsInWorld && _lethal!=null) _lethal.ReleasePlayer();
            Clear();
            return;
        }

        _ended.Clear();
        foreach (var (id, play) in _plays)
        {
            try
            {
                if (!play.Live && !Ready() && play.Local)
                {
                    _ended.Add(id);
                    continue;
                }
                var prior=play.Blackout;
                var active=play.Tick(_clips!, _kick!, Now);
                if (active && !play.Local) play.SyncTarget(this,id);
                if (prior>.85f && play.Blackout==0 && (play.Local || play.TrainingView) && play!=_lethal)
                    _uncover=Time.time+.26f;
                if (!active)
                {
                    _ended.Add(id);
                }
                else if (play.Local)
                {
                    _last = play.Index + 1;
                }
            }
            catch (Exception error)
            {
                RLog.Error($"[MoreThanLittleThings] Execution preview stopped: {error}");
                _ended.Add(id);
            }
        }

        foreach (var id in _ended)
        {
            End(id);
        }
    }

    private void End(ulong id)
    {
        if (_plays.Remove(id, out var play))
        {
            play.Dispose();
        }
    }

    internal void Clear(bool unloading=true)
    {
        _lethal?.ReleasePlayer(unloading);
        _attacker=null;
        _cutUntil=_reviveUntil=_protectedUntil=0;
        ExecutionEffects.ClearDrops();
        _scans=0;
        _pending = 0;
        foreach (var play in _plays.Values)
        {
            play.Dispose();
        }
        _plays.Clear();
        _uncover=0;
        if (_mouseRing!=null) UnityEngine.Object.Destroy(_mouseRing);
        if (_dial!=null) UnityEngine.Object.Destroy(_dial);
        if (_needle!=null) UnityEngine.Object.Destroy(_needle);
        if (_mashStrip!=null) UnityEngine.Object.Destroy(_mashStrip);
        _mouseRing=_mashStrip=_dial=_needle=null;
        _candidate = 0;
        ExecutionEffects.ClearAudio();
    }

    private sealed partial class Playback : IDisposable
    {
        private static readonly int[][] Hits = {
            new[] { 24, 98 }, new[] { 26, 103 }, new[] { 28, 39, 78 }, new[] { 25, 45, 89 }, new[] { 17, 70, 104 },
            new[] { 31, 78 }, new[] { 36, 104 }, new[] { 20, 40, 66, 119 }, new[] { 12, 55, 132 },
            new[] { 22, 82, 111 }, new[] { 26, 39, 154 }, new[] { 25, 78, 145, 175, 186, 197, 208, 224 }, new[] { 18, 107 },
            new[] { 21, 87 }, new[] { 24, 133 }, new[] { 22, 86, 110, 132, 155 }, new[] { 16, 45, 183, 239 },
            new[] { 21, 67, 86, 118 }, new[] { 24, 90, 126 }, new[] { 22, 61, 116 }
        };
        private int _impact;
        private float _pulse;
        private Vector3 _anchor;
        private readonly List<Renderer> _hidden = new();
        private readonly Transform _root;
        private readonly ExecutionRig _player;
        private readonly bool _third;
        private readonly bool _all;
        private readonly Vector3[] _victim = new Vector3[Points];
        private readonly Vector3[] _attacker = new Vector3[Points];
        private ExecutionActor? _actor;
        private Sons.Wearable.Race.PlayerRaceSystem? _thirdBody;
        private Transform? _camera;
        private Vector3 _camPos;
        private Quaternion _camRot;
        private Vector3 _origin;
        private Quaternion _facing;
        private float _start;
        private float _playTime;
        internal bool Local { get; }
        internal int Index { get; private set; }

        internal Playback(Transform root, ExecutionRig rig, bool local, bool third, int index, float start)
        {
            _root = root;
            _player = rig;
            Local = local;
            _third = third;
            _all = index == All;
            Index = _all ? 0 : index - 1;
            _start = start;
        }

        private void HideHeld(GameObject? held)
        {
            if (held == null)
            {
                return;
            }
            foreach (var renderer in held.GetComponentsInChildren<Renderer>(true))
            {
                if (!renderer.forceRenderingOff)
                {
                    _hidden.Add(renderer);
                    renderer.forceRenderingOff = true;
                }
            }
        }

        private void CoverVictim()
        {
            HideHeld(_standIn ?? _root.gameObject);
            if (!Local || _standIn!=null) return;
            var race=LocalPlayer.RaceSystem;
            if (race!=null)
            {
                HideHeld(race.GetHead());
                HideHeld(race._arms);
            }
            var clothing=LocalPlayer.ClothingSystem;
            if (clothing!=null)
                foreach (var piece in clothing._clothingHookupData)
                    if (piece!=null && piece.Instance!=null) HideHeld(piece.Instance.gameObject);
            foreach (var skin in LocalPlayer.Transform.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (skin.forceRenderingOff) continue;
                _hidden.Add(skin);
                skin.forceRenderingOff=true;
            }
        }

        private void RejoinEnemy(float blend)
        {
            if (Enemy==null || _actor==null || Saved && Flopped) return;
            if (Saved && _enemyAnimator!=null)
            {
                CheckLanding();
                if (blend>0 || _groundPose!=null) ResumeMotion();
            }
            if (blend<=0) return;
            if (_groundPose!=null && _riseAt==0)
            {
                if (!LiveOnGround) return;
                _floorBlend=Mathf.Min(blend,_floorBlend+Time.deltaTime*3);
                blend=_floorBlend;
            }
            MatchEnemy(blend);
        }

        private void MatchEnemy(float blend)
        {
            var stage=_actor!.Stage;
            var hip=_actor.Hip;
            var anchor=hip!=null && _liveHip!=null ? Vector3.Lerp(hip.position,_liveHip.position,blend) : Vector3.zero;
            _blended.Add((stage,stage.localPosition,stage.localRotation));
            stage.position=Vector3.Lerp(stage.position,Enemy!.transform.position,blend);
            stage.rotation=Quaternion.Slerp(stage.rotation,Enemy.transform.rotation,blend);
            foreach (var (copy,real) in _bones)
            {
                if (copy==null || real==null) continue;
                _blended.Add((copy,copy.localPosition,copy.localRotation));
                copy.localPosition=Vector3.Lerp(copy.localPosition,real.localPosition,blend);
                copy.localRotation=Quaternion.Slerp(copy.localRotation,real.localRotation,blend);
            }
            if (hip!=null && _liveHip!=null && _groundPose!=null) hip.position=anchor;
        }

        internal void Restore()
        {
            if (_camera != null)
            {
                _camera.localPosition = _camPos;
                _camera.localRotation = _camRot;
            }
            _camera = null;
            foreach (var (bone,position,rotation) in _blended)
            {
                if (bone==null) continue;
                bone.localPosition=position;
                bone.localRotation=rotation;
            }
            _blended.Clear();
            _player.Restore();
            _boot?.Restore();
        }

        private static void Sample(Vector3[] dst, Vector3[] src, float f, int count, Vector3 origin, Quaternion facing)
        {
            var a = Mathf.Clamp(Mathf.FloorToInt(f), 0, count - 1);
            var b = System.Math.Min(a + 1, count - 1);
            for (var j = 0; j < Points; j++)
            {
                dst[j] = origin + facing * Vector3.Lerp(src[a * Points + j], src[b * Points + j], f - a);
            }
        }

        private Vector3 Contact(int hit)
        {
            var head = _player.Head.position;
            var chest = _player.Chest;
            var up = Vector3.up;
            var front = _facing*Vector3.forward;
            var side = _facing*Vector3.right;
            return Index switch
            {
                0 when hit==1 => head+up*.193f,
                1 => hit==0 ? chest+front*.14f+up*.105f : Position(-.06f,.24f,-.51f),
                2 => Vector3.Lerp(_player.Point(0),chest,.77f),
                3 => chest+up*.018f,
                4 when hit==0 => _player.Point(13),
                4 when hit==1 => head+up*.174f,
                4 => head+front*.103f+up*.084f,
                5 or 6 => (Index==5 ? hit==1 : hit==0) ? head+front*.1f+up*.05f : chest+front*.1f,
                8 => head+side*.102f+up*.068f+front*.053f,
                9 when hit==0 => chest+front*.14f+up*.065f,
                9 => Vector3.Lerp(_player.Point(0),chest,.82f)+up*.148f,
                11 when hit==1 => head+side*.088f+up*.09f,
                11 when hit==2 => _player.Point(0)+up*.15f,
                11 when hit>=3 => Vector3.Lerp(chest,_player.Point(0),hit==5 ? .4f : .08f)+up*.109f+side*(hit==7 ? 0 : hit%2==0 ? .064f : -.064f),
                10 => _player.Point(3)+up*.11f,
                12 when hit==0 => _player.Point(0)+front*.117f+up*.012f,
                12 => head+front*.076f+up*.046f,
                13 => hit==0 ? chest+front*.12f : Vector3.Lerp(chest,_player.Point(0),.46f)+up*.134f,
                14 => Vector3.Lerp(_player.Point(5),_player.Point(11),.5f),
                15 when hit==0 => chest+front*.125f,
                15 => Vector3.Lerp(head,chest,hit%2==1 ? .76f : .31f)+up*.112f,
                16 when hit is 0 or 2 => (_player.Point(10)+_player.Point(16))*.5f,
                16 => chest+up*.12f,
                17 when hit==0 => (_player.Point(9)+_player.Point(15))*.5f,
                17 => chest+up*.09f+side*(hit==1 ? .095f : hit==2 ? -.095f : 0),
                18 when hit==0 => (_player.Point(10)+_player.Point(16))*.5f,
                18 when hit==1 => _player.Point(0)+up*.06f,
                18 => chest+up*.11f,
                19 when hit==0 => Vector3.Lerp(_player.Point(9),_player.Point(10),.55f),
                19 => (_player.Point(10)+_player.Point(16))*.5f,
                _ => head+front*.115f+up*.064f+side*(hit%2==0 ? -.028f : .028f)
            };
        }

        private static readonly Vector3[] Horns = {
            new(.103f,.3253f,.0936f), new(-.062f,.296f,-.1206f), new(-.1553f,.256f,.063f)
        };
        private static readonly Vector3 HornCenter = (Horns[0]+Horns[1]+Horns[2])/3;
        private static readonly Quaternion HornPlane = Quaternion.FromToRotation(
            Vector3.Cross(Horns[2]-Horns[1],Horns[0]-Horns[1]),Vector3.up);
        private Quaternion _hornRotation;
        private float _hornWeight;

        private void Choreograph(float frame,int[] hits)
        {
            if (_prop!=null)
            {
                Weapon(frame);
                return;
            }
            var actor = _actor!;
            var forward = _facing*Vector3.forward;
            var right = _facing*Vector3.right;
            var nearest = 0;
            for (var i=1;i<hits.Length;i++)
                if (Mathf.Abs(frame-hits[i])<Mathf.Abs(frame-hits[nearest])) nearest=i;
            var last = nearest==hits.Length-1;
            var dt = frame-hits[nearest];
            var contact = Contact(nearest);
            var weight = Window(dt,-8,-.3f,1.5f,8);
            var grip = .32f;
            var joint = 2;
            if (Index==2)
            {
                weight = Window(frame,15,28,78,85);
                joint = 4;
                var spine = (_player.Chest-_player.Point(0)).normalized;
                var outward = Vector3.Cross(right,spine).normalized;
                outward.y = Mathf.Max(0f,outward.y);
                outward = (outward+forward*.06f).normalized;
                _hornRotation = Quaternion.LookRotation(Vector3.Cross(right,outward),-outward) *
                    HornPlane;
                contact -= _hornRotation*(HornCenter*actor.Wrist(4).lossyScale.x);
                _hornWeight = weight;
            }
            else if (Index==10)
            {
                weight = Window(frame,21,32,160,181);
                grip = .29f+.43f*weight;
            }
            else if (Index==12)
            {
                var kick=Window(frame,8,17,19,27);
                var strike=Window(frame,97,106,108,117);
                var ankle=Contact(0)+forward*.11f-Vector3.up*.054f;
                _attacker[21]+=(ankle-_attacker[16])*kick;
                _attacker[16]=Vector3.Lerp(_attacker[16],ankle,kick);
                Hand(13,Contact(1)+forward*.078f,-forward,strike);
                actor.Hold(.85f,.94f);
                actor.Pose(_attacker,.84f,kick>0 ? 16 : 13,contact,kick+strike);
                return;
            }
            else if (Index==11 && frame>=126)
            {
                GroundAttack(frame,hits);
                return;
            }
            else if (Index==4)
            {
                if (nearest==0)
                {
                    joint = 7;
                    weight = Window(frame,7,16,28,39);
                    grip = .42f;
                }
                else
                {
                    var doubleStrike = Index==4 && !last;
                    joint = doubleStrike ? 2 : 13;
                    var down = last || doubleStrike;
                    var direction = down ? (Vector3.down-forward*.32f).normalized : (right-forward*.71f).normalized;
                    weight = Window(dt,-10,-.4f,1.4f,9);
                    grip = Mathf.Lerp(.44f,1,Window(dt,-15,-7,5,14));
                    var center = contact-direction*.081f;
                    Hand(doubleStrike ? 13 : joint,center-(doubleStrike ? right*.061f : Vector3.zero),direction,weight);
                    if (doubleStrike) Hand(7,center+right*.061f,direction,weight);
                }
            }
            else if (Index==11)
            {
                joint = nearest==1 ? 10 : 16;
                _attacker[joint] = Vector3.Lerp(_attacker[joint],contact+forward*.055f,weight);
            }
            else if (Index==7 && (last || Strain>0))
            {
                joint = 15;
                var knee = Vector3.Lerp(_attacker[15],contact+forward*.055f,weight);
                var block=Window(frame,83,94,111,118);
                if (block>0)
                {
                    var hip=_attacker[14];
                    var length=Mathf.Clamp((_attacker[15]-hip).magnitude,.35f,.48f);
                    var height=.012f+.054f*Drive(Now-HoldAt)-.067f*_effort-.021f*PushBeat;
                    var direction=(-forward+right*.14f+Vector3.up*(height/length)).normalized;
                    knee=Vector3.Lerp(knee,hip+direction*length,block);
                    weight=Mathf.Max(weight,block);
                    contact=knee;
                }
                _attacker[16] += (knee-_attacker[15])*.79f;
                _attacker[15] = knee;
                if (block>0)
                {
                    var tucked=knee+forward*.19f-Vector3.up*.395f;
                    tucked.y=Mathf.Max(tucked.y,_origin.y+.105f);
                    _attacker[16]=Vector3.Lerp(_attacker[16],tucked,block);
                }
            }
            else
            {
                joint = nearest%2==0 ? 13 : 7;
                var direction = -forward;
                var punch = Index==7;
                grip = Mathf.Lerp(.38f,1f,Window(dt,-12,-6,4,13));
                if (punch && !last)
                {
                    var start = nearest==0 ? -12 : Mathf.Max(-12,(hits[nearest-1]-hits[nearest])*.5f);
                    var end = (hits[nearest+1]-hits[nearest])*.5f;
                    weight = Window(dt,start,-1f,2.5f,Mathf.Min(end,10));
                }
                Hand(joint,contact-direction*.081f,direction,weight);
            }
            actor.Pose(_attacker,grip,joint,contact,weight);
            if (Index==7 && frame is >83 and <118)
            {
                var brace=Window(frame,83,94,111,118);
                var knee=actor.Wrist(15).position;
                var center=Vector3.Lerp(knee,actor.Wrist(14).position,.105f)+Vector3.up*.036f;
                var leftGap=_player.BraceKnee(7,_victim,center,forward,right,brace);
                var rightGap=_player.BraceKnee(13,_victim,center,forward,right,brace);
                if (_lastFrame<102 && frame>=102) RLog.Msg($"[MoreThanLittleThings] Knee palm errors in meters L {leftGap:F3}, R {rightGap:F3} (-1 missing knuckle).");
            }
        }

        private void Strike(int hit)
        {
            var last = hit==Hits[Index].Length-1;
            var contact = Index==19 && last ? _player.Chest : Contact(hit);
            if (Index is 13 or 14 or 17 or 19 && last) _actor!.Slam(_player.Chest);
            var blood = Index switch
            {
                2 => hit!=1,
                3 => hit!=1,
                4 or 9 or 12 or 14 => hit!=0,
                11 => hit!=2,
                17 or 18 => hit>0,
                16 or 19 => last,
                8 => hit==1,
                10 => false,
                _ => true
            };
            if (Local && (blood || Index>=13))
            {
                var actual = _prop!=null ? _prop.Tip : _actor!.ImpactPoint;
                if (Index==2) actual = _actor!.Wrist(4).TransformPoint(HornCenter);
                if (Index==9 && hit==1) actual = _prop!.ShaftPoint(contact);
                if (Index==9 && hit==2) actual = _prop!.Tip;
                if (Index==1) actual = _prop!.EffigyContact(last);
                if (Index==3) actual = _prop!.ShaftPoint(contact);
                if (Index==16 && hit==1 || Index==19 && last)
                    RLog.Msg($"[MoreThanLittleThings] Execution {Index+1} ground impact, hips {(_player.Point(0).y-_origin.y)*100:F1} cm above origin.");
                else RLog.Msg($"[MoreThanLittleThings] Execution {Index+1} hit {hit+1} estimated offset {(actual-contact).magnitude*100f:F1} cm.");
            }
            var voice = Index switch
            {
                14 when hit==0 => "player_gasp_air",
                16 when !last => "combat/player_ouch_melee",
                12 when last => "player_death_blow",
                8 when hit==1 => "player_onfire",
                9 when hit==1 => "player_impale_artifact",
                9 when hit==2 => "player_gasp_air",
                2 or 3 when hit==0 => "player_impale_artifact",
                10 when hit==1 => "player_gasp_air",
                1 when last => "player_impale_artifact",
                4 or 12 when hit==0 => "player_gasp_air",
                4 when hit==1 => "combat/player_ouch_heavy",
                _ when last => "player_death_blow",
                0 or 1 or 7 or 12 => hit%2==0 ? "combat/player_ouch_heavy" : "combat/player_ouch_melee",
                _ => "player_hurt"
            };
            if ((Index!=8 || hit==1) && !(Index==11 && hit is 4 or 6))
                Cue("event:/player/player_vox/"+voice,_player.Head.position,.84f);
            if (Index==8)
            {
                if (hit==1)
                {
                    Cue("event:/combat/bottle_smash",contact,.94f);
                    _prop!.Ignite(_player,Local && !_third ? LocalPlayer.MainCamTr : null);
                }
                if (last)
                {
                    _prop!.Extinguish();
                }
            }
            if (Index==9 && hit==1) _prop!.Stain();
            if (!blood) return;
            var side = hit%2==0 ? 1f : -1f;
            var impact = contact+_facing*new Vector3(.026f*side,.018f,.026f);
            var crush=Index==13 && last;
            _actor!.Burst(impact,_facing,side,crush ? 1.42f : 1f,crush);
            if (Index!=8)
            {
                var path = Index is 2 or 3 or 9 or 18 || Index==1 && last || Index==11 && hit>=3
                    ? GameTools.ResolveEvent("Spear_impact_flesh","Spear")
                    : GameTools.ResolveEvent("creepyHitsFlesh","CreepyHits");
                Cue(path,contact,.85f);
            }
            if (Index==2)
            {
                foreach (var tip in Horns)
                    _actor.Burst(_actor.Wrist(4).TransformPoint(tip),_facing,tip.x<0 ? -1 : 1,.65f);
            }

        }

        private static readonly int[] Landing = {110,46,96,110,84,60,55,138,132,38,39,94,51,41,133,41,45,43,43,44};
        private float _lastFrame;
        private void Accent(float frame)
        {
            bool Crossed(float at) => _lastFrame<at && frame>=at && frame-at<7f;
            if (Index==0 && Crossed(39))
            {
                Cue("event:/player/foley/body_fall",_victim[0],.53f);
                _pulse = .48f;
            }
            if (Index==2 && (Crossed(47) || Crossed(61) || Crossed(74)))
            {
                _pulse = .39f;
                Cue("event:/player/foley/climb/climb_strain",_player.Chest,.52f);
            }
            if (Index==1 && Crossed(177)) Cue("event:/player/player_vox/player_death_blow",_player.Head.position,.46f);
            if (Index==8 && Crossed(97)) _pulse = .48f;
            if (Index==9)
            {
                if (Crossed(138) || Crossed(188) || Crossed(223))
                {
                    var point = Contact(1);
                    _actor!.Burst(point,_facing,frame>150 ? -1 : 1,.29f);

                    if (frame<150) Cue("event:/player/foley/climb/climb_strain",_player.Chest,.52f);
                }
                if (Crossed(241)) Cue("event:/player/player_vox/player_death_blow",_player.Head.position,.47f);
            }
            if (Index==10)
            {
                if (Crossed(2)) Cue("event:/player/foley/climb/climb_strain",_actor!.Center,.75f);
                if (Crossed(63) || Crossed(98))
                {
                    Cue(GameTools.ResolveEvent("creepyHitsFlesh","CreepyHits"),_actor!.Center,.57f);
                    _pulse = .5f;
                }
                if (Crossed(64)) _struggle = ExecutionEffects.Struggle(_player.Head.position);
            }
            if (Index==11 && (Crossed(9) || Crossed(69) || Crossed(116) || Crossed(245))) Cue("event:/SotF Events/Mutant SFX/mutantWhooshes/whoosh_Elise_flips",_actor!.Face,.65f);
            if (Index==11 && Crossed(266)) Cue("event:/player/foley/body_fall",_actor!.Center,.43f);
            if (Index==11 && Crossed(145) || Index==13 && Crossed(87) || Index==15 && Crossed(86) || Index==16 && Crossed(213) || Index==18 && (Crossed(90) || Crossed(126)) || Index==17 && Crossed(118))
            {
                Cue("event:/player/foley/body_fall_huge",_player.Chest,.84f);
                _pulse=1;
            }
            if ((Index==11 && Crossed(153)) || (Index==16 && Crossed(112)) || (Index==14 && Crossed(70)))
                Cue("event:/player/foley/climb/climb_strain",_player.Chest,.66f);
            if (Local && Index==14 && Crossed(93))
                RLog.Msg($"[MoreThanLittleThings] John 2 lift: hips {_player.Point(0).y-_origin.y:F2} m, shoulder gap {(_actor!.ImpactPoint-Contact(0)).magnitude*100:F1} cm.");
            if (Local && Index==16 && (Crossed(20) || Crossed(195)))
                RLog.Msg($"[MoreThanLittleThings] Twins grip: pivot {_actor!.Center.y-_origin.y:F2} m, head {_actor.Face.y-_origin.y:F2} m.");
            _lastFrame = frame;
        }

        private int _breath;
        private bool _landedBody;

        private readonly List<(FMOD.Studio.EventInstance Sound,float Volume)> _sounds = new();
        private FMOD.Channel _struggle;

        private void Cue(string path, Vector3 at, float volume)
        {
            if (string.IsNullOrEmpty(path) || !FMOD_StudioSystem.TryGetInstance(out var studio)) return;
            var sound = studio.GetEvent(path);
            if (!sound.isValid()) return;
            _sounds.Add((sound,volume));
            sound.set3DAttributes(FMODUnity.RuntimeUtils.To3DAttributes(at));
            sound.setVolume(Mathf.Clamp01(volume));
            var result = sound.start();
            if (result!=FMOD.RESULT.OK) RLog.Warning($"[MoreThanLittleThings] Cannot play {path}: {result}");
        }

        private void StopSounds()
        {
            if (_struggle.hasHandle())
            {
                _struggle.stop();
                _struggle = default;
            }
            foreach (var (sound,_) in _sounds)
            {
                if (!sound.isValid()) continue;
                var result = sound.stop(FMOD.Studio.STOP_MODE.IMMEDIATE);
                if (result!=FMOD.RESULT.OK) RLog.Warning($"[MoreThanLittleThings] Cannot stop execution audio: {result}");
                sound.release();
            }
            _sounds.Clear();
            if (_ringing) ExecutionEffects.StopRing();
            _ringing = false;
        }

        private void FinishClip()
        {
            ClosePrompt();
            if (Countering) _landed=true;
            _counterAt=float.PositiveInfinity;
            _failedAt=float.PositiveInfinity;
            _lastPress=float.NegativeInfinity;
            _moved=0;
            _effort=0;
            ShowHeld();
            _rollOffset=Vector3.zero;
            Blackout=0;
            StopSounds();
            _wave?.Dispose();
            _wave = null;
            _veil = 0;
            _prop?.Dispose();
            _prop = null;
            _actor?.Dispose();
            _actor = null;
            if (_thirdBody != null && _thirdBody == LocalPlayer.RaceSystem)
            {
                _thirdBody.SwitchToFirstPerson();
            }
            _thirdBody = null;
        }

        internal bool Tick(Clip[] clips, Clip kick, float now)
        {
            if (_root == null || !_player.Alive || (Local && _root != LocalPlayer.Animator.transform))
            {
                return false;
            }
            if (Live && (Enemy==null || Enemy.IsDead()))
            {
                _landed=true;
                return false;
            }
            if (_riseAt>0) return GroundRecovery(now);
            if (Kicking && PlayKick(kick, now, out var active))
            {
                return active || GroundRecovery(now);
            }
            var gameEye=Local ? LocalPlayer.MainCamTr.position : Vector3.zero;
            var gameView=Local ? LocalPlayer.MainCamTr.rotation : Quaternion.identity;
            if (Countering) return Counter(clips[Index],now,gameEye,gameView);
            var defensePhase=Phase(now);
            var elapsed = now - _start - Delay(now);
            if (elapsed < 0)
            {
                return true;
            }
            if (Index>=13)
            {
                if (_actor==null || defensePhase>0 && defensePhase<1) _playTime=elapsed;
                else
                {
                    var step=Mathf.Min(Time.deltaTime,.038f);
                    var next=Mathf.MoveTowards(_playTime+step,elapsed,step*.14f);
                    _playTime=Mathf.Max(_playTime,Mathf.Clamp(next,elapsed-.034f,elapsed+.034f));
                }
                elapsed=_playTime;
            }
            var clip = clips[Index];
            var leadTime = ApproachSeconds[Index];
            var rate = ActionRate[Index];
            var duration = leadTime + (clip.Frames - Lead[Index]) / rate;
            if (elapsed >= duration)
            {
                if (Local)
                {
                    if (Index>=13) InspectActors($"after {Index+1}");
                    RLog.Msg($"[MoreThanLittleThings] Finished execution {Index + 1}, {_impact}/{Hits[Index].Length} impacts.");
                }
                FinishClip();
                if (!_all || Index + 1 >= clips.Length)
                {
                    return false;
                }
                _start=now+.7f;
                Index++;
                return true;
            }

            if (_actor == null)
            {
                if (Enemy!=null && IsArcher(Enemy))
                {
                    RLog.Msg($"[MoreThanLittleThings] Skipped execution for newly assigned archer {Enemy._worldSimUniqueId}.");
                    return false;
                }
                if (Local && Index>=13) InspectActors($"before {Index+1}");
                _lastFrame = -Lead[Index];
                _breath = 0;
                _landedBody = false;
                _impact = 0;
                _pulse = 0f;
                if (_standIn == null)
                {
                    _anchor = _root.position;
                    _origin = _player.Floor;
                    var direction = Live ? _arrival-_origin : _root.forward;
                    direction.y = 0;
                    _facing = Quaternion.LookRotation(direction.sqrMagnitude < .001f ? Vector3.forward : direction.normalized);
                }
                _entryTime=now;
                _player.ResetPose();
                _viewReady = false;
                _landed=_avoidedImpact=_reversedBottle=false;
                _actor = new ExecutionActor();
                try
                {
                    Transform? appearance=null;
                    if (UsesCannibalAppearance(Index))
                    {
                        if (Enemy!=null) appearance=Enemy.transform;
                        else
                        {
                            var nearest=2500f;
                            foreach (var source in GameTools.ActiveActors())
                            {
                                if (source==null || source.IsDead() || Variant(source.TypeId)!=Index+1 || IsArcher(source)) continue;
                                var distance=(source.transform.position-_origin).sqrMagnitude;
                                if (distance>=nearest) continue;
                                nearest=distance;
                                appearance=source.transform;
                            }
                        }
                        if (Local && appearance!=null)
                            RLog.Msg($"[MoreThanLittleThings] Execution {Index+1} appearance from {appearance.name} #{appearance.GetInstanceID()}.");
                    }
                    _actor.Create(Enemies[Index], _origin, _facing * Quaternion.Euler(0, 180, 0),Lead[Index]/leadTime,rate,appearance);
                    if (Index is 0 or 1 or 3 or 8 or 9)
                    {
                        _prop = new ExecutionEffects(Index, _actor.Stage);
                    }
                    MaskEnemy();
                    _cried = _ringing = false;
                }
                catch (Exception error) when (_all)
                {
                    RLog.Warning($"[MoreThanLittleThings] Skipping {Titles[Index]}: {error}");
                    FinishClip();
                    _start=now+.7f;
                    Index++;
                    return Index < clips.Length;
                }
                if (Local && _third && LocalPlayer.RaceSystem != null && !LocalPlayer.RaceSystem._debugThirdPerson &&
                    LocalPlayer.AnimControl != null && !LocalPlayer.AnimControl.IsThirdPerson())
                {
                    _thirdBody = LocalPlayer.RaceSystem;
                    _thirdBody.SwitchToThirdPerson();
                }
                if (Local)
                {
                    if (_hidden.Count == 0)
                    {
                        HideHeld(LocalPlayer.Inventory.LeftHandItem?.ItemObject);
                        HideHeld(LocalPlayer.Inventory.RightHandItem?.ItemObject);
                    }
                    RLog.Msg($"[MoreThanLittleThings] Execution {Index + 1} - {Titles[Index]}");
                }
            }
            if (!Live && _standIn == null && (_root.position - _anchor).sqrMagnitude > .36f)
            {
                RLog.Msg($"[MoreThanLittleThings] Execution {Index + 1} interrupted by movement.");
                return false;
            }

            _actor.Stage.position=_origin;
            var entry=Mathf.SmoothStep(0,1,(now-_entryTime)/.33f);
            var cutoff=Index==13 ? .54f : Accepts(Index,Rescue.Gun) ? -.04f : -.57f;
            _rescuable = now < Deadline+cutoff;
            var attackFacing = _facing * Quaternion.Euler(0, 180, 0);
            var hits = Hits[Index];
            var frame = elapsed < leadTime
                ? 1f + Lead[Index] * (elapsed / leadTime - 1f)
                : 1f + (elapsed - leadTime) * rate;
            var sampleFrame=Index==19 ? Mathf.Min(78,frame) : frame;
            var track=Index==17 ? 18 : Index;
            if (Index==17) sampleFrame=frame<0 ? frame*69/57 : Mathf.Min(frame,72)+Mathf.Max(0,frame-118);
            Sample(_victim, clips[track].Player, sampleFrame + Lead[track] - 1, clips[track].Frames, _origin, _facing);
            if (Index>=13 && Index!=16)
                CreatureExecution.Carry(Enemies[Index],frame,_victim,_origin,_facing);
            var approach = Mathf.Clamp01((frame + Lead[Index]) / Lead[Index]);
            var grab = Window(approach, .1f, .33f, .76f, 1f);
            var cry = Window(approach, .34f, .45f, .64f, .8f);
            if (Index<13 && Index is not (5 or 6))
            {
                var range = Index switch
                {
                    0 => 1.30f, 1 => .96f, 3 => 1.37f,
                    2 => .94f, 4 => .84f, 7 => .92f, 9 => .83f, 8 => .89f, 10 => .71f, 11 => .83f, 12 => 2.37f,
                    _ => 1.09f
                };
                var enemy = _origin + _facing * Vector3.forward * range;
                if (Index==12) enemy+=_facing*new Vector3(.10f,0,.36f*Window(frame,21,48,81,105));
                Sample(_attacker, clip.Enemy, frame + Lead[Index] - 1, clip.Frames, enemy, attackFacing);
                var offset = Vector3.up * _actor.HeightOffset;
                for (var j = 0; j < Points; j++)
                {
                    if (j is not (9 or 10 or 15 or 16 or 19 or 21))
                    {
                        _attacker[j] += offset;
                    }
                }
            }
            if (Index is 0 or 2 or 3)
            {
                var blend = Index==0 ? Mathf.SmoothStep(1,0,(frame+15)/26) :
                    Index==2 ? Mathf.SmoothStep(1,0,(frame+5)/25) : Mathf.SmoothStep(1,0,(frame+6)/23);
                _actor.Locomotion(_attacker,elapsed,blend,_origin.y,Index==0);
            }
            if (Index is not (5 or 6))
            {
                if (Index<13) _actor.Ground(_attacker,_origin.y);
                _player.Ground(_victim,_origin.y);
            }
            var release=Index switch {
                1 => 176, 2 => 101, 3 => 110, 9 => 241, 12 => 190,
                _ => Mathf.Max(hits[^1]+2,Landing[Index])
            };
            _player.RestVariant=Index;
            _player.Release=Mathf.Clamp01((frame-release)/Mathf.Clamp(clip.Frames-Lead[Index]-release-3,12,28));
            if (Index is 5 or 6 && _player.Release>0) _player.Ground(_victim,_origin.y);
            Struggle();
            Resist(frame,cry);
            _player.Apply(_victim, paired: true);
            if (_standIn==null) _player.BlendPose(entry);
            if (Index==13 && frame>=hits[^1])
            {
                if (_impact<2) CoverVictim();
                foreach (var renderer in _hidden)
                    if (renderer!=null) renderer.forceRenderingOff=true;
            }
            if (Index is 1 or 3 && Strain>0) _player.HoldStick(Wrench(frame),_facing,GuardAxis,Strain);
            else if (Index==1) _player.HoldStick(Position(-.06f,.54f,-.51f),_facing);
            if (Index>=13)
            {
                var nearest=0;
                for (var i=1;i<hits.Length;i++)
                    if (Mathf.Abs(frame-hits[i])<Mathf.Abs(frame-hits[nearest])) nearest=i;
                _actor.PoseCreature(frame,hits,nearest,_player,Contact(nearest),struggle:Timed ? 0 : Strain*Drive(Now-HoldAt));
            }
            else if (Index is 5 or 6)
            {
                var target = Index == 5 && frame < 1 ? _player.Head.position : Contact(frame > (hits[0] + hits[1]) * .5f ? 1 : 0);
                if (Index==5 && Strain>0)
                {
                    target=Vector3.Lerp(target,BlockPoint,Strain);
                    grab=Mathf.Max(grab,Strain);
                }
                _actor.PoseDemon(frame, hits, target, Index == 5 ? grab : 0f, Index == 5 ? cry : 0f, _player.Head.position);
                Shriek(approach,frame);
            }
            else
            {
                _actor.SetVictim(_player);
                Grapple(frame);
                Choreograph(frame, hits);
                Expression(frame,approach,hits);
                if (Index==2)
                {
                    var head = _actor.Wrist(4);
                    head.rotation = Quaternion.Slerp(head.rotation,_hornRotation,_hornWeight);
                }
            }
            if (Live && frame<(Index==13 ? hits[0] : 1))
            {
                var towards=Vector3.ProjectOnPlane(_arrival-_origin,Vector3.up);
                var staged=Vector3.ProjectOnPlane(_actor.Center-_origin,Vector3.up);
                var contactTime=Index==13 ? (hits[0]-1)/rate : 0;
                var approachTime=Mathf.Max(.1f,_start+leadTime+contactTime-_entryTime);
                var fraction=Mathf.Clamp01((now-_entryTime)/approachTime);
                var approachEnd=Mathf.Min(towards.magnitude,Index==13 ? 1.42f : Index==15 ? 2.04f : 1.12f);
                var follow=Vector3.Lerp(towards,_facing*Vector3.forward*approachEnd,fraction);
                var blendAt=Index==13 ? .68f : .42f;
                var correction=Mathf.SmoothStep(1,0,(fraction-blendAt)/(1-blendAt));
                _actor.Stage.position+=(follow-staged)*correction;
            }
            if (Index==15 && Live && Enemy!=null && BoltNetwork.isServerOrNotRunning && frame<4)
            {
                var forward=_facing*Vector3.forward;
                var gap=Vector3.Dot(Enemy.transform.position-_origin,forward);
                var target=Mathf.Max(1.22f,Vector3.Dot(_actor.Center-_origin,forward)-.34f);
                var step=Mathf.Min(gap-target,Time.deltaTime*5f);
                var from=Enemy.transform.position+Vector3.up*.7f;
                var mask=Construction.Utils.Layers.GroundMask;
                if (step>0 && !Physics.Raycast(from,-forward,out _,step+.32f,mask,QueryTriggerInteraction.Ignore) &&
                    Physics.Raycast(from-forward*step,Vector3.down,out var ground,1.1f,mask,QueryTriggerInteraction.Ignore) &&
                    ground.normal.y>.74f && Mathf.Abs(ground.point.y-Enemy.transform.position.y)<.34f)
                    Enemy.SetPositionAndRotation(ground.point,_facing*Quaternion.Euler(0,180,0));
            }
            if (Live && entry<1) RejoinEnemy(1-entry);
            if (_breath==0 && approach>=.43f)
            {
                Cue("event:/player/foley/breathing/breathe_in",_player.Head.position,.57f);

                _breath++;
            }
            if (_breath==1 && frame>=hits[0]+(Index==10 ? 33 : 19))
            {
                if (Index is not (1 or 4 or 7 or 8 or 9 or 10 or 12)) Cue("event:/player/foley/climb/climb_strain",_player.Chest,.61f);
                _breath++;
            }
            if (!_landedBody && frame>=Landing[Index])
            {
                _landedBody = true;
                Cue(Index is 2 or 3 or 6 or 9 or 10 or >=13 ? "event:/player/foley/body_fall_huge"
                    : "event:/player/foley/body_fall",_victim[0],.73f);
                _pulse = Mathf.Max(_pulse,.55f);
            }
            Accent(frame);
            _actor.UpdateBlood();
            while (_impact < hits.Length && frame >= hits[_impact])
            {
                if (frame - hits[_impact] < rate * .15f || Index==13 && _impact==1)
                {
                    _pulse = Index == 8 && _impact == 0 ? 0f : 1f;
                    try
                    {
                        Strike(_impact);
                    }
                    catch (Exception error)
                    {
                        RLog.Warning($"[MoreThanLittleThings] Skipping impact effects for {Titles[Index]}: {error.Message}");
                    }
                }
                _impact++;
            }
            var remaining = duration-elapsed;
            if (Local && (!BoltNetwork.isRunning || Index==13))
            {
                var fadeTime=Mathf.Min(.82f,(clip.Frames-Lead[Index]-release)/rate);
                Blackout=Index==13 && !_third ? (frame>=hits[^1] ? 1f : 0f)
                    : Mathf.SmoothStep(0,1,(fadeTime-remaining)/Mathf.Max(.14f,fadeTime-.1f));
            }
            if (remaining<.55f)
            {
                var gain = Mathf.SmoothStep(0,1,(remaining-.04f)/.51f);
                foreach (var (sound,volume) in _sounds)
                    if (sound.isValid()) sound.setVolume(volume*gain);
            }
            _pulse *= Mathf.Exp(-Time.deltaTime * 9f);
            if (Local)
            {
                _camera = LocalPlayer.MainCamTr;
                _camPos = _camera.localPosition;
                _camRot = _camera.localRotation;
                if (_third)
                {
                    var boss = Index == 6;
                    var target = _origin + _facing * (boss ? new Vector3(0, 1.46f, 1.12f) : new Vector3(0, 1.04f, Index == 5 ? .9f : .53f));
                    var fall = Mathf.SmoothStep(0, 1, (frame - hits[^1]) / 24f);
                    if (Index is 2 or 3)
                    {
                        var rush = 1f-Mathf.SmoothStep(0,1,approach);
                        target = _victim[0] + _facing*new Vector3(0,.16f+.35f*fall,.43f+1.7f*rush);
                    }
                    else target -= _facing * new Vector3(0,.27f,.42f)*fall;
                    if (Index is 1 or 4 or 9 or 10 or 11)
                        target -= _facing * new Vector3(0,.32f,.62f)*Mathf.SmoothStep(0,1,(frame-(Index==4 ? 66 : 25))/31);
                    var launch = Index==10 ? 1-Mathf.SmoothStep(0,1,(frame+64)/103) : 0f;
                    target += _facing*Vector3.forward*(1.48f*launch);
                    var distance = (boss ? 5.32f : Index == 5 ? 3.74f : Index is 0 or 2 or 3 or 4 ? 3.36f : 2.93f) + .24f * fall;
                    var side = Index is 1 or 7 or 12 ? -1f : 1f;
                    var angle = Index is 1 or 11 ? .65f : Index is 3 or 7 ? .08f : Index==9 ? -.47f : .32f;
                    var height = Index is 6 or 2 ? .075f : Index is 10 or 9 ? .38f : .19f;
                    if (Index is 2 or 3) distance += (1-approach)*3.26f;
                    if (Index==2)
                    {
                        var cast = Mathf.SmoothStep(0,1,(frame-76)/28);
                        target += _facing*Vector3.forward*(1.19f*cast);
                        distance += 1.07f*cast;
                    }
                    distance += 1.51f*launch;
                    if (Index>=13)
                    {
                        var torso = Vector3.Lerp(_actor.Center,_actor.Face,.32f);
                        target=Vector3.Lerp(_player.Chest,torso,.42f)+Vector3.up*.13f;
                        distance=3.62f+.53f*(torso-_player.Chest).magnitude;
                        if (Index==14)
                        {
                            target=Vector3.Lerp(target,Position(0,1.88f,1.67f),Window(frame,14,45,129,155));
                            distance=5.36f;
                        }
                        if (Index==19)
                        {
                            var high=Window(frame,66,87,107,129);
                            target=Vector3.Lerp(target,Position(0,1.84f,1.1f),high);
                            distance+=1.45f*high;
                        }
                        if (Index==15)
                        {
                            var mount=Window(frame,48,74,161,188);
                            target=Vector3.Lerp(target,Position(0,.81f,-1.25f),mount*.79f);
                            distance-=.57f*mount;
                        }
                        height=Index==14 ? .12f : Index==13 ? .18f : .28f;
                        angle=Index==15 ? -.54f : Index==16 ? -.26f : .21f;
                    }
                    if (Index==12)
                    {
                        target=Vector3.Lerp(_player.Chest,_actor.Center,.49f);
                        distance=3.28f+.35f*(1-approach);
                        height=.21f;
                    }
                    var cameraPoint=target+_facing*new Vector3(side*distance,distance*height,distance*angle);
                    if (Index>=13 && _viewReady)
                        cameraPoint=Vector3.Lerp(_eye,cameraPoint,1-Mathf.Exp(-Time.deltaTime*10));
                    _camera.position=cameraPoint;
                    var view=Quaternion.LookRotation(target-_camera.position);
                    _camera.rotation=Index>=13 && _viewReady ? Quaternion.Slerp(_view,view,1-Mathf.Exp(-Time.deltaTime*12)) : view;
                    _viewReady=true;
                    _eye=_camera.position;
                    _view=_camera.rotation;
                }
                else
                {
                    DirectView(frame, approach, cry, hits);
                }
                var ringing = Index == 5 ? Window(frame,-78,-58,-28,43) :
                    Index==6 ? Window(frame,125,134,161,194) : 0f;
                var shake = (_pulse + .49f*ringing) * (_third ? (Index is 13 or 14 or 19 && frame>=hits[^1] ? .62f : .15f) : .8f);
                if (shake > .002f)
                {
                    var phase = elapsed * 56f;
                    _camera.rotation *= Quaternion.Euler(2.7f*Mathf.Sin(phase)*shake,1.65f*Mathf.Cos(phase*.79f)*shake,
                        1.42f*Mathf.Sin(phase*1.19f)*shake);
                    _camera.position += _camera.rotation * new Vector3(.013f*Mathf.Cos(phase),.017f*Mathf.Sin(phase*.92f),0) * shake;
                }
                if (entry<1)
                {
                    _camera.position=Vector3.Lerp(gameEye,_camera.position,entry);
                    _camera.rotation=Quaternion.Slerp(gameView,_camera.rotation,entry);
                    Blackout=Mathf.Max(Blackout,.38f*Mathf.Sin(Mathf.PI*entry));
                }
            }
            return true;
        }

        private void ShowHeld()
        {
            foreach (var renderer in _hidden)
            {
                if (renderer != null)
                {
                    renderer.forceRenderingOff = false;
                }
            }
            _hidden.Clear();
        }

        public void Dispose()
        {
            try
            {
                Restore();
                ReleaseActor();
                RemoveTarget();
                ShowHeld();
                FinishClip();
            }
            finally { ReleasePlayer(); }
            if (_standIn != null)
            {
                UnityEngine.Object.Destroy(_standIn);
            }
        }
    }
}
