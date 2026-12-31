using System;
using Bolt;
using RedLoader;
using Sons.Weapon;
using Construction.Utils;
using TheForest.Utils;
using UnityEngine;
using UnityEngine.InputSystem;

namespace MoreThanLittleThings.Modules;

internal sealed partial class ExecutionPreview
{
    internal const float StaggerSeconds = 2f;
    private const byte RescueCode = 255;
    private const ulong Training = ulong.MaxValue;
    private Clip? _kick;
    private GUIStyle? _label;
    private ulong _candidate;

    private enum Rescue : byte { Kick, Gun, Weapon, Cross }

    private static bool Accepts(int index,Rescue method) => index switch
    {
        5 => method is Rescue.Kick or Rescue.Cross,
        6 => method is Rescue.Gun or Rescue.Cross,
        13 or 14 or 18 or 19 => method==Rescue.Gun,
        15 or 16 or 17 => method is Rescue.Gun or Rescue.Weapon,
        _ => method==Rescue.Kick
    };

    private static string Hint(int index) => index switch
    {
        5 => "[ F ]   KICK   /   USE CROSS",
        6 => "SHOOT   /   USE CROSS",
        13 => "FIRE AT HOLEY",
        14 => "SHOOT JOHN 2",
        18 => "SHOOT VIRGINIA",
        19 => "SHOOT LEGSY",
        15 or 16 or 17 => "HIT WITH A WEAPON",
        _ => "[ F ]   KICK"
    };

    private static void RescueShot(Sons.Weapon.RangedWeaponController __instance)
    {
        var preview=_instance;
        if (preview==null || preview._plays.Count==0 || !AnimalFearModule.Guns.Contains(__instance.ItemId) || !Ready()) return;
        var cam=LocalPlayer.MainCamTr;
        var distance=55f;
        ulong target=0;
        foreach (var (id,play) in preview._plays)
        {
            if (play.Local || !Accepts(play.Index,Rescue.Gun) || !play.InReach(LocalPlayer.Animator.transform,Rescue.Gun)) continue;
            if (play.ShotDistance(cam,distance) is not { } hit) continue;
            target=id;
            distance=hit;
        }
        if (target!=0) preview.Interrupt(target,Rescue.Gun);
        else RLog.Msg($"[{ModMain.ModName}] Rescue shot missed or obstructed. Candidate {preview._candidate}.");
    }

    private static void CrossUsed(CrossController __instance)
    {
        var preview=_instance;
        if (preview==null || preview._candidate==0 || !Ready()) return;
        var inv=LocalPlayer.Inventory;
        if (inv.RightHandItem?.ItemObject?.GetComponentInChildren<CrossController>(true)!=__instance &&
            inv.LeftHandItem?.ItemObject?.GetComponentInChildren<CrossController>(true)!=__instance) return;
        if (preview._plays.TryGetValue(preview._candidate,out var play) &&
            Vector3.Dot(LocalPlayer.MainCamTr.forward,(play.Target-LocalPlayer.MainCamTr.position).normalized)>.87f)
            preview.Interrupt(preview._candidate,Rescue.Cross);
    }

    private bool IsKicker(Transform root)
    {
        foreach (var play in _plays.Values)
        {
            if (play.Kicking && play.Kicker == root)
            {
                return true;
            }
        }
        return false;
    }

    private void CheckRescue()
    {
        _candidate = 0;
        if (!Ready() || TheForest.DebugConsole.GetInstance()?._showConsole == true)
        {
            return;
        }
        foreach (var play in _plays.Values)
        {
            if (play.Local || play.Kicker == LocalPlayer.Animator.transform)
            {
                return;
            }
        }
        var cam = LocalPlayer.MainCamTr;
        var best = .56f;
        foreach (var (id, play) in _plays)
        {
            if (!play.InReach(LocalPlayer.Animator.transform))
            {
                continue;
            }
            var score = Vector3.Dot((play.Target - cam.position).normalized, cam.forward);
            if (score > best)
            {
                best = score;
                _candidate = id;
            }
        }
        if (_candidate == 0 || Keyboard.current?.fKey.wasPressedThisFrame != true)
        {
            return;
        }
        Interrupt(_candidate,Rescue.Kick);
    }

    private void Interrupt(ulong id,Rescue method)
    {
        if (!Ready() || !_plays.TryGetValue(id,out var victim) || victim.Local ||
            !Accepts(victim.Index,method) || !victim.InReach(LocalPlayer.Animator.transform,method)) return;
        var at = Now + (method==Rescue.Kick ? .1f : 0f);
        if (id == Training)
        {
            victim.Interrupt(LocalPlayer.Animator.transform, at, method);
        }
        else if (BoltNetwork.isRunning && LocalPlayer.Entity != null)
        {
            if (!BoltNetwork.isServer || victim.Interrupt(LocalPlayer.Animator.transform, at, method))
            {
                SendRescue(id, victim.Start, LocalPlayer.Entity.networkId.PackedValue, at, method);
            }
        }
        _candidate = 0;
    }

    private void SendRescue(ulong id, float start, ulong rescuer, float at, Rescue method)
    {
        var msg = NewPacket(26, BoltNetwork.isServer ? GlobalTargets.AllClients : GlobalTargets.OnlyServer);
        msg.Packet.WriteULong(id);
        msg.Packet.WriteByte(RescueCode);
        msg.Packet.WriteFloat(start);
        msg.Packet.WriteULong(rescuer);
        msg.Packet.WriteFloat(at);
        msg.Packet.WriteByte((byte)method);
        Send(msg);
    }

    private void ReceiveKick(ulong id, float start, ulong rescuer, float at, Rescue method, BoltConnection sender)
    {
        if (id == rescuer || id == Training || rescuer == 0 || !float.IsFinite(at) || Mathf.Abs(at - Now) > 1.5f ||
            !_plays.TryGetValue(id, out var victim) || victim.Start != start || !Accepts(victim.Index,method) || victim.Kicking || _plays.ContainsKey(rescuer))
        {
            return;
        }
        var entity = BoltNetwork.FindEntity(new NetworkId(rescuer));
        if (entity == null)
        {
            return;
        }
        var root = entity == LocalPlayer.Entity ? LocalPlayer.Animator.transform : entity.transform.Find("PlayerAnimator");
        if (root == null || IsKicker(root))
        {
            return;
        }
        if (BoltNetwork.isServer)
        {
            if ((entity.source?.ConnectionId != sender.ConnectionId && !entity.IsController(sender)) || !victim.InReach(root,method))
            {
                return;
            }
            at = Now + .12f;
            if (victim.Interrupt(root, at,method))
            {
                SendRescue(id, start, rescuer, at,method);
            }
        }
        else if (sender.ConnectionId == BoltNetwork.server?.ConnectionId)
        {
            victim.Interrupt(root, at,method);
        }
    }

    internal void Draw()
    {
        if (_plays.Count == 0 && _uncover<=Time.time) return;
        var old = GUI.color;
        var black=Mathf.SmoothStep(0,1,(_uncover-Time.time)/.26f);
        foreach (var play in _plays.Values)
        {
            if (play.Local || play.Kicker==LocalPlayer.Animator.transform || play.TrainingView) black=Mathf.Max(black,play.Blackout);
            if (play.Prompt) DrawEscape(play.Progress,play.Timed,play.Instruction);
            if (play.Veil > 0)
            {
                GUI.color = new Color(.9f,.23f,.025f,play.Veil);
                GUI.DrawTexture(new Rect(0,0,Screen.width,Screen.height), Texture2D.whiteTexture);
            }
        }
        if (_candidate != 0 && _plays.ContainsKey(_candidate))
        {
            var size = Mathf.Max(27, Screen.height * .039f);
            var rect = new Rect(Screen.width * .5f - size * 3.35f, Screen.height * .64f, size * 6.7f, size);
            GUI.color = new Color(.025f,.025f,.025f,.83f);
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            _label ??= new GUIStyle { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
            _label.fontSize = Mathf.RoundToInt(size*.47f);
            _label.normal.textColor = Color.white;
            GUI.color = Color.white;
            var candidate=_plays[_candidate];
            var hint=candidate.Index==5 && !candidate.InReach(LocalPlayer.Animator.transform,Rescue.Kick) ?
                "USE CROSS   /   MOVE CLOSER" : Hint(candidate.Index);
            GUI.Label(rect,hint,_label);
        }
        if (black>0)
        {
            GUI.color=new Color(0,0,0,black);
            GUI.DrawTexture(new Rect(0,0,Screen.width,Screen.height),Texture2D.whiteTexture);
        }
        GUI.color = old;
    }

    private sealed partial class Playback
    {
        private GameObject? _standIn;
        internal bool TrainingView => _standIn!=null;
        private ExecutionRig? _boot;
        private readonly Vector3[] _kickPose = new Vector3[Points];
        private float _kickTime=float.PositiveInfinity;
        private float _gap;
        private readonly Vector3[] _escape = new Vector3[Points];
        private Vector3 _from;
        private Quaternion _aim;
        private bool _rescuable;
        private bool _landed;
        internal Transform? Kicker { get; private set; }
        private Rescue _method;
        private GameObject? _hitBox;
        internal bool Kicking => float.IsFinite(_kickTime);
        internal float Start => _start;
        internal float Veil => Local && !_third ? _veil : 0;
        internal Vector3 Target => _actor!.Center;
        internal void RemoveTarget()
        {
            if (_hitBox==null) return;
            GameTools.UnregisterShotTarget(_hitBox);
            _hitBox.SetActive(false);
            UnityEngine.Object.Destroy(_hitBox);
            _hitBox=null;
        }

        internal float? ShotDistance(Transform cam,float limit)
        {
            var radius=Index switch { 13 => 1.14f, 6 => .94f, 14 or 18 or 19 => .72f, _ => .53f };
            var found=false;
            for (var j=0;j<5;j++)
            {
                var point=Vector3.Lerp(Target,_actor!.Face,j*.25f);
                if (j==0) point-=Vector3.up*.36f;
                var delta=point-cam.position;
                var depth=Vector3.Dot(cam.forward,delta);
                if (depth<=0) continue;
                var chord=radius*radius-(delta-cam.forward*depth).sqrMagnitude;
                if (chord<0) continue;
                var entry=Mathf.Max(.01f,depth-Mathf.Sqrt(chord));
                if (entry>=limit) continue;
                limit=entry;
                found=true;
            }
            if (!found) return null;
            if (Physics.Raycast(cam.position,cam.forward,out var wall,limit,Physics.DefaultRaycastLayers & ~Layers.PlayerMask,QueryTriggerInteraction.Ignore)
                && wall.collider.gameObject!=_hitBox && (Enemy==null || !wall.collider.transform.IsChildOf(Enemy.transform))) return null;
            return limit;
        }

        internal void SyncTarget(ExecutionPreview preview,ulong id)
        {
            if (_actor==null || Kicking || Countering || !_rescuable || !Accepts(Index,Rescue.Weapon))
            {
                RemoveTarget();
                return;
            }
            if (_hitBox==null)
            {
                _hitBox=new GameObject("MTLT rescue target");
                _hitBox.layer=Layers.Prop;
                var anchor=_hitBox.AddComponent<Rigidbody>();
                anchor.useGravity=false;
                anchor.isKinematic=true;
                var shape=_hitBox.AddComponent<CapsuleCollider>();
                shape.radius=Index is 6 or 13 ? .87f : Index is 15 or 16 ? .42f : .55f;
                shape.height=shape.radius*2+ .45f;
                var body=LocalPlayer.Rigidbody;
                foreach (var own in LocalPlayer.Transform.GetComponentsInChildren<Collider>())
                    if (own!=null && !own.isTrigger && own.attachedRigidbody==body)
                        Physics.IgnoreCollision(shape,own,true);
                GameTools.RegisterShotTarget(_hitBox,data =>
                {
                    if (data==null || !data.IsPlayer || data.IsPlayerTrap) return;
                    if (data.ImpactType==ImpactType.Projectile && data.ProjectileType is ImpactProjectileType.Bullet or
                        ImpactProjectileType.HeavyBullet or ImpactProjectileType.ShotgunBuckshot or ImpactProjectileType.ShotgunSlug)
                        return;
                    if (data.ImpactType==ImpactType.Explosion || data.ImpactType==ImpactType.Projectile && data.ProjectileType!=ImpactProjectileType.None ||
                        data.ImpactType==ImpactType.Melee && data.MeleeType!=ImpactMeleeType.ElectricFence)
                        preview.Interrupt(id,Rescue.Weapon);
                });
            }
            _hitBox.transform.position=Target;
        }

        internal bool InReach(Transform root,Rescue? method=null)
        {
            if (_actor == null || !_rescuable || Kicking || Countering || root == null)
            {
                return false;
            }
            var offset = Target - root.position;
            var range=method switch {
                Rescue.Kick => 1.85f, Rescue.Cross => 8f,
                Rescue.Gun or Rescue.Weapon => 55f,
                _ => Accepts(Index,Rescue.Gun) ? 55f : Index==5 ? 8f : 1.85f
            };
            return Mathf.Abs(offset.y)<Mathf.Max(3.6f,range) && offset.x*offset.x+offset.z*offset.z<=range*range;
        }

        internal void Train()
        {
            var look = Vector3.ProjectOnPlane(LocalPlayer.MainCamTr.forward, Vector3.up).normalized;
            if (look.sqrMagnitude < .001f)
            {
                look = _root.forward;
            }
            _facing = Quaternion.LookRotation(Vector3.Cross(Vector3.up, look));
            var distance=Accepts(Index,Rescue.Gun) && !Accepts(Index,Rescue.Weapon) ? 4.2f : 1.66f;
            _origin = _player.Floor + look * distance - _facing * Vector3.forward * .48f;
            _standIn = new GameObject("MTLT Rescue victim");
            _standIn.transform.position = _origin;
            _standIn.transform.rotation = _facing;
            var race = LocalPlayer.RaceSystem;
            var switchView = race != null && !race._debugThirdPerson &&
                LocalPlayer.AnimControl != null && !LocalPlayer.AnimControl.IsThirdPerson();
            try
            {
                if (switchView) race!.SwitchToThirdPerson();
                if (!ExecutionRig.CopyBody(default, _standIn.transform, out _, _player))
                {
                    throw new InvalidOperationException("Unable to assemble the full player outfit for rescue.");
                }
            }
            finally
            {
                if (switchView) race!.SwitchToFirstPerson();
            }
        }

        internal bool Interrupt(Transform root, float at, Rescue method)
        {
            if (!Accepts(Index,method) || _actor == null || Kicking || Countering)
            {
                return false;
            }
            if (method==Rescue.Kick)
            {
                _boot=ExecutionRig.Bind(root);
                if (_boot==null) return false;
                Kicker=root;
            }
            _method=method;
            _kickTime = at;
            _from = _boot?.Floor ?? root.position;
            var axis = Vector3.ProjectOnPlane(Target - _from, Vector3.up);
            _gap = axis.magnitude;
            _aim = Quaternion.LookRotation(axis.sqrMagnitude > .001f ? axis : root.forward);
            _rescuable=false;
            return true;
        }

        private bool PlayKick(Clip kick, float now, out bool active)
        {
            var t = now - _kickTime;
            var recoil = t - (_method==Rescue.Kick ? .4f : 0);
            active = recoil < StaggerSeconds;
            if (!active || _actor == null || _boot!=null && !_boot.Alive && !_landed)
            {
                active = false;
                Blackout=0;
                return true;
            }
            if (_boot!=null && _boot.Alive && t >= 0 && t <= .93f)
            {
                var drive = Window(t,0,.32f,.48f,.93f);
                var extend = Window(t,.17f,.37f,.42f,.66f);
                var stride = Mathf.Clamp(_gap - .83f, -.25f, .96f) * drive;
                Sample(_kickPose, kick.Player, 36f + t * kick.Rate * 1.5f, kick.Frames, _from + _aim * Vector3.forward * stride, _aim);
                _boot.Apply(_kickPose, kick: extend);
                _boot.BlendPose(Window(t,0,.19f,.55f,.92f));
                if (Kicker == LocalPlayer.Animator.transform)
                {
                    _camera = LocalPlayer.MainCamTr;
                    _camPos = _camera.localPosition;
                    _camRot = _camera.localRotation;
                    _camera.position += _aim * new Vector3(.045f, .047f, stride * .64f) * drive;
                    _camera.rotation = Quaternion.Slerp(_camera.rotation, _aim * Quaternion.Euler(27f, 0, -6f), drive * .69f);
                }
            }
            if (recoil < 0)
            {
                return false;
            }
            if (!_landed)
            {
                _landed = true;
                Blackout=0;
                ClosePrompt();
                ReleasePlayer();
                Disarm(false);
                _veil = 0;
                _prop?.Extinguish();
                _wave?.Dispose();
                _wave = null;
                ShowHeld();
                StopSounds();
                GameTools.PlayEvent(GameTools.ResolveEvent("creepyHitsFlesh", "CreepyHits"), Target, .55f);
                RLog.Msg($"[MoreThanLittleThings] {_method} interrupted execution. Attacker staggered for 2 seconds.");
            }
            if (_thirdBody!=null && recoil>=.23f)
            {
                _thirdBody.SwitchToFirstPerson();
                _thirdBody=null;
            }
            if (_standIn==null && recoil<.67f)
            {
                var returnWeight=Mathf.SmoothStep(0,1,recoil/.66f);
                _player.Apply(_victim,paired:true);
                _player.BlendPose(1-returnWeight);
                if (Local)
                {
                    _camera=LocalPlayer.MainCamTr;
                    _camPos=_camera.localPosition;
                    _camRot=_camera.localRotation;
                    _camera.position=Vector3.Lerp(_eye,_camera.position,returnWeight);
                    _camera.rotation=Quaternion.Slerp(_view,_camera.rotation,returnWeight);
                }
            }
            if (Local || Kicker==LocalPlayer.Animator.transform || _standIn!=null)
                Blackout=(_third ? .87f : .45f)*Window(recoil,0,.21f,.27f,.63f);
            if (_standIn != null)
            {
                Blackout=Mathf.Max(Blackout,Mathf.SmoothStep(0,1,(recoil-StaggerSeconds+.32f)/.25f));
                var rise = Mathf.SmoothStep(0, 1, recoil / 1.2f);
                var backward = _facing * Vector3.back;
                var escape = backward * (.38f * rise) - Vector3.up * (.175f * Mathf.Sin(rise * Mathf.PI));
                for (var i = 0; i < Points; i++)
                {
                    _escape[i] = _victim[i] + (i is 9 or 10 or 15 or 16 or 19 or 21 ? backward * .32f * rise : escape);
                }
                _player.Apply(_escape, paired: true);
            }
            _actor.Recoil(_aim * Vector3.forward, recoil,Index==13 && _impact>=2);
            if (recoil>=.88f) RejoinEnemy(Mathf.SmoothStep(0,1,(recoil-StaggerSeconds+.62f)/.62f));
            _actor.UpdateBlood();
            return true;
        }
    }
}
