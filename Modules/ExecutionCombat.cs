using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Bolt;
using HarmonyLib;
using RedLoader;
using Sons.Ai.Vail;
using Sons.Cutscenes;
using Sons.Player.Stats;
using Sons.Weapon;
using TheForest.Utils;
using UnityEngine;
using UnityEngine.InputSystem;
using GameInput = Sons.Input.InputSystem;

namespace MoreThanLittleThings.Modules;

internal sealed partial class ExecutionPreview
{
    private const byte CombatCode=253;
    private const float Grace=1.75f;
    private static ExecutionPreview? _instance;
    private static readonly HashSet<int> HeldActors=new();
    private static readonly HashSet<int> RecoveringActors=new();
    private static VailActor? _attacker;
    private static int _attackFrame;
    private static float _protectedUntil;
    private static float _reviveUntil;
    private static Playback? _lethal;
    private static float _nextEscape;
    private static bool CombatDefense => Settings.ExecutionEscape.Value && Time.time>=_nextEscape;
    internal static void ResetEscapeCooldown() => _nextEscape=0;
    private static bool _finishing;
    private static float _cutUntil;
    internal static bool Protected => SessionSync.Active && (_lethal!=null ||
        Settings.RecoveryImmunity.Value && (Time.time<_protectedUntil || Time.time<_reviveUntil || Time.time<_cutUntil));

    internal void Install(HarmonyLib.Harmony harmony)
    {
        void Hook(Type type,string name,string method,bool after=false)
        {
            var patch=new HarmonyMethod(typeof(ExecutionPreview),method);
            harmony.Patch(AccessTools.Method(type,name),prefix:after ? null : patch,postfix:after ? patch : null);
        }
        Hook(typeof(PlayerStats),nameof(PlayerStats.HealedMp),nameof(Reviving));
        Hook(typeof(PlayerStats),nameof(PlayerStats.FinalizeResetFromHeal),nameof(Revived),true);
        Hook(typeof(PlayerDeathCutsceneBase),nameof(PlayerDeathCutsceneBase.InitializeLocalPlayer),nameof(Captured));
        Hook(typeof(PlayerDeathCutsceneBase),nameof(PlayerDeathCutsceneBase.DoLocalPlayerOutroPhase),nameof(Captured));
        Hook(typeof(PlayerDeathCutsceneBase),nameof(PlayerDeathCutsceneBase.CleanupLocalPlayer),nameof(CutFree),true);
        Hook(typeof(PlayerStats),nameof(PlayerStats.Hit),nameof(AllowHit));
        Hook(typeof(Vitals),nameof(Vitals.ApplyDamage),nameof(AllowDamage));
        Hook(typeof(Vitals),nameof(Vitals.SetHealth),nameof(AllowHealth));
        Hook(typeof(Vitals),nameof(Vitals.SetTargetHealth),nameof(AllowTarget));
        Hook(typeof(RangedWeaponController),nameof(RangedWeaponController.FireWeapon),nameof(RescueShot),true);
        Hook(typeof(CrossController),nameof(CrossController.OnItemActivated),nameof(CrossUsed),true);
        Hook(typeof(VailActor),nameof(VailActor.Tick),nameof(AllowTick));
        Hook(typeof(VailActor),nameof(VailActor.SetMeleeWeaponEnabled),nameof(AllowSwing));
        Hook(typeof(PlayerStats),nameof(PlayerStats.OnImpact),nameof(Impact));
        Hook(typeof(PlayerStats),nameof(PlayerStats.OnNetworkHit),nameof(NetworkHit));
        Hook(typeof(PlayerStats),nameof(PlayerStats.CheckDeath),nameof(CheckDeath));
        Hook(typeof(PlayerStats),nameof(PlayerStats.StartDeathRoutine),nameof(EnterCapture));
        Hook(typeof(Sons.VitalsGui),nameof(Sons.VitalsGui.RefreshGui),nameof(ExecutionHealth),true);
        _instance=this;
    }

    private static void ExecutionHealth(Sons.VitalsGui __instance)
    {
        if (_lethal==null || _lethal.Saved) return;
        __instance._healthElementDef.ApplyFactor(0);
        __instance._targetHealthElementDef.ApplyFactor(0);
        __instance._healthVitalityClampedElementDef.ApplyFactor(0);
        __instance._healthPaddingHighlightElementDef.ApplyFactor(0);
        __instance._healthAmountIndicator.Apply(0);
    }

    private static bool EnterCapture(PlayerStats __instance,DeathType deathType)
    {
        if (!_finishing || BoltNetwork.isRunning || __instance!=LocalPlayer.Stats || __instance._doFinalDeath ||
            __instance._maxDeathCount>0 && __instance._playerDeathCount>=__instance._maxDeathCount) return true;
        __instance._deathType=deathType;
        RLog.Msg($"[{ModMain.ModName}] Going directly to the single-player capture after {deathType}.");
        __instance.CheckFirstDeathRoutineNoPrompt();
        return false;
    }

    private static void Reviving(PlayerStats __instance,bool instant)
    {
        if (__instance==LocalPlayer.Stats && BoltNetwork.isRunning && SessionSync.Active)
            _reviveUntil=Time.time+(instant ? Grace : 15);
    }

    private static void Revived(PlayerStats __instance)
    {
        if (__instance!=LocalPlayer.Stats || !BoltNetwork.isRunning) return;
        _reviveUntil=0;
        _protectedUntil=Time.time+Grace;
    }

    private static void Captured(PlayerDeathCutsceneBase __instance)
    {
        if (__instance.IsCoopPlayerProxy || !SessionSync.Active || !Settings.RecoveryImmunity.Value) return;
        WaterGoreAndSharksModule.ClearBleeding();
        _cutUntil=Time.time+90;
    }

    private static void CutFree(PlayerDeathCutsceneBase __instance)
    {
        if (__instance.IsCoopPlayerProxy) return;
        _cutUntil=0;
        if (Settings.RecoveryImmunity.Value) WaterGoreAndSharksModule.ClearBleeding();
        _protectedUntil=Time.time+Grace;
    }

    private static bool AllowHit(PlayerStats __instance,Vector3 attackerPos,ImpactType impactType,bool blocked)
    {
        if (__instance!=LocalPlayer.Stats || _finishing) return true;
        if (Protected) return false;
        if (impactType==ImpactType.Projectile) _attacker=null;
        if (!blocked && Settings.Executions.Value && SessionSync.Active && impactType==ImpactType.Melee &&
            (_attacker==null || _attackFrame!=Time.frameCount)) TrackAttacker(attackerPos);
        return impactType!=ImpactType.Melee || _attacker==null || _attackFrame!=Time.frameCount || (AllowActor(_attacker) && !ExecutionEffects.Disarmed(_attacker));
    }

    private static bool AllowDamage(Vitals __instance,float value)
    {
        if (_finishing || value<=0 || __instance!=LocalPlayer.Vitals) return true;
        if (Protected) return false;
        if (value<__instance.GetHealth()) return true;
        return AllowFatalHit();
    }

    private static bool AllowFatalHit()
    {
        if (!Settings.Executions.Value || !SessionSync.Active || _finishing) return true;
        if (_attacker!=null && _attackFrame==Time.frameCount &&
            BeginLethal(_attacker.ClassId==VailActorClassId.Creepy ? DeathType.Creepy : DeathType.Mutant)) return false;
        RLog.Msg($"[{ModMain.ModName}] Lethal damage passed to game. Source {_attacker?.TypeId}, frame gap {Time.frameCount-_attackFrame}, world view {Ready()}.");
        return true;
    }

    private static bool AllowHealth(Vitals __instance,float value)
    {
        if (__instance!=LocalPlayer.Vitals || _finishing || value>=__instance.GetHealth()) return true;
        return !Protected && (value>0 || AllowFatalHit());
    }

    private static bool AllowTarget(Vitals __instance,float value)
    {
        if (__instance!=LocalPlayer.Vitals || _finishing || value>=__instance.GetTargetHealthFactor()*__instance.GetMaxHealth()) return true;
        return !Protected && (value>0 || AllowFatalHit());
    }

    private static bool AllowTick(VailActor __instance) =>
        AllowActor(__instance) || RecoveringActors.Contains(__instance.GetInstanceID());

    private static bool AllowSwing(VailActor __instance,bool value) =>
        !value || (AllowActor(__instance) && !ExecutionEffects.Disarmed(__instance));

    private static bool AllowActor(VailActor __instance) =>
        HeldActors.Count==0 || !HeldActors.Contains(__instance.GetInstanceID());

    private static bool Impact(PlayerStats __instance,IImpactSender sender,IImpactData data)
    {
        if (__instance!=LocalPlayer.Stats) return true;
        if (Protected) return false;
        _attacker=null;
        if (SessionSync.Active && Settings.Executions.Value && sender!=null && data!=null && !data.IsPlayer && !data.IsPlayerTrap && !data.WasBlocked)
        {
            var weapon=sender.TryCast<Sons.Gameplay.MeleeWeapon>();
            _attacker=weapon!=null ? weapon._ownerActor : sender.GetRootTransform()?.GetComponentInParent<VailActor>();
            if (_attacker==null && data.ImpactType==ImpactType.Melee) TrackAttacker(data.Center);
            _attackFrame=Time.frameCount;
            if (data.ImpactType==ImpactType.Melee && _attacker!=null && (!AllowActor(_attacker) || ExecutionEffects.Disarmed(_attacker))) return false;
        }
        return true;
    }

    private static bool NetworkHit(PlayerStats __instance,ImpactType impactType,Vector3 attackerPos)
    {
        if (__instance!=LocalPlayer.Stats) return true;
        if (Protected) return false;
        _attacker=null;
        if (!SessionSync.Active || !Settings.Executions.Value || impactType!=ImpactType.Melee || attackerPos==Vector3.zero) return true;
        TrackAttacker(attackerPos);
        return _attacker==null || (AllowActor(_attacker) && !ExecutionEffects.Disarmed(_attacker));
    }

    private static void TrackAttacker(Vector3 attackerPos)
    {
        _attacker=null;
        if (attackerPos==Vector3.zero || LocalPlayer.Transform==null) return;
        var best=4.84f;
        foreach (var actor in GameTools.ActiveActors())
        {
            if (actor==null || actor.IsDead() || Variant(actor.TypeId)==0) continue;
            var sq=(actor.transform.position-attackerPos).sqrMagnitude;
            if (sq>=best) continue;
            best=sq;
            _attacker=actor;
        }
        _attackFrame=Time.frameCount;
    }

    private static bool CheckDeath(PlayerStats __instance,DeathType deathTypeSource)
    {
        if (_finishing || __instance!=LocalPlayer.Stats || _instance==null) return true;
        if (_lethal!=null) return false;
        if (LocalPlayer.Vitals==null || LocalPlayer.Vitals.GetHealth()>0 ||
            deathTypeSource is not (DeathType.Mutant or DeathType.Creepy or DeathType.Unknown)) return true;
        return !BeginLethal(deathTypeSource);
    }

    private static readonly Lazy<Type?> ArcherMod=new(() =>
        Array.Find(AppDomain.CurrentDomain.GetAssemblies(),a=>a.GetName().Name=="CannibalArchers_new")?.GetType("CannibalArchers.ModMain"));

    private static bool IsArcher(VailActor actor)
    {
        if (actor.TypeId is not (VailActorTypeId.Andy or VailActorTypeId.Billy or VailActorTypeId.Carl or VailActorTypeId.Danny or VailActorTypeId.PaintedMale)) return false;
        try
        {
            var type=ArcherMod.Value;
            if (type==null) return false;
            var mod=type.GetField("_instance",BindingFlags.Static|BindingFlags.NonPublic)!.GetValue(null);
            if (mod==null) return false;
            const BindingFlags fields=BindingFlags.Instance|BindingFlags.NonPublic;
            var archers=(IDictionary)type.GetField("_archers",fields)!.GetValue(mod)!;
            var id=actor._worldSimUniqueId;
            if (id==0) id=actor.GetInstanceID();
            if (archers.Contains(id)) return true;
            if (actor._worldSimUniqueId==0) return false;
            var settings=type.GetField("_settings",fields)!.GetValue(mod)!;
            var chance=(double)settings.GetType().GetField("Chance")!.GetValue(settings)!;
            var roll=unchecked((uint)(id*-1640531535))>>8;
            return chance>0 && roll/16777216.0*chance<1;
        }
        catch (Exception error)
        {
            RLog.Error($"[MoreThanLittleThings] Cannibal Archers lookup failed: {error.Message}");
            return true;
        }
    }

    private static int Variant(VailActorTypeId type) => type switch
    {
        VailActorTypeId.Andy or VailActorTypeId.Danny or VailActorTypeId.Billy or VailActorTypeId.PaintedMale or VailActorTypeId.Henry or VailActorTypeId.FacelessMale => 13,
        VailActorTypeId.Crystal or VailActorTypeId.Destiny or VailActorTypeId.PaintedFemale => 8,
        VailActorTypeId.MuddyFemale => 11,
        VailActorTypeId.MissPuffy => 5,
        _ => Array.IndexOf(Enemies,type)+1
    };

    private static bool BeginLethal(DeathType deathTypeSource)
    {
        if (_instance==null || !Settings.Executions.Value || !Ready() || Protected || _attacker==null ||
            Time.frameCount-_attackFrame>1 || LocalPlayer.Stats==null || LocalPlayer.Stats.PlayerIsDowned) return false;
        var actor=_attacker;
        var index=Variant(actor.TypeId);
        if (index==0 || ExecutionEffects.Disarmed(actor) || actor.IsDead() || (actor.transform.position-LocalPlayer.Transform.position).sqrMagnitude>64f ||
            LocalPlayer.FpCharacter==null) return false;
        _attacker=null;
        var id=0UL;
        var actorId=0UL;
        if (BoltNetwork.isRunning)
        {
            var net=actor._actorNetworked;
            if (LocalPlayer.Entity==null || !LocalPlayer.Entity.isAttached || net==null || !net.IsValidNetworkEntity()) return false;
            id=LocalPlayer.Entity.networkId.PackedValue;
            actorId=net.entity.networkId.PackedValue;
        }
        var start=Now+(BoltNetwork.isRunning ? .18f : 0);
        if (index==14 && (actor.transform.position-LocalPlayer.Transform.position).sqrMagnitude<12.25f) start-=1.36f;
        _instance._pending=0;
        _instance.End(Training);
        if (!_instance.Begin(id,index,start,true,actor,defense:CombatDefense)) return false;
        var play=_instance._plays[id];
        play.Cause=deathTypeSource;
        try
        {
            play.LockPlayer();
            _lethal=play;
            if (BoltNetwork.isRunning) _instance.PublishCombat(id,index,start,actorId);
            RLog.Msg($"[{ModMain.ModName}] Lethal hit from {actor.TypeId}, execution {index}.");
            return true;
        }
        catch (Exception error)
        {
            RLog.Error($"[{ModMain.ModName}] Failed to start execution: {error}");
            _lethal=null;
            _instance.End(id);
            return false;
        }
    }

    private void PublishCombat(ulong id,int index,float start,ulong actorId)
    {
        var msg=NewPacket(22,BoltNetwork.isServer ? GlobalTargets.AllClients : GlobalTargets.OnlyServer);
        msg.Packet.WriteULong(id);
        msg.Packet.WriteByte(CombatCode);
        msg.Packet.WriteFloat(start);
        msg.Packet.WriteByte((byte)(index+(_plays[id].DefenseEnabled ? 32 : 0)));
        msg.Packet.WriteULong(actorId);
        Send(msg);
    }

    private void ReceiveCombat(ulong id,float start,int index,ulong actorId,Transform root)
    {
        var defense=index>32;
        if (defense) index-=32;
        if (index<1 || index>Enemies.Length || actorId==0 || !Settings.Executions.Value) return;
        var entity=BoltNetwork.FindEntity(new NetworkId(actorId));
        if (entity==null) return;
        var net=entity.GetComponent<VailActorNetworked>();
        var actor=net==null ? null : net._vailActor;
        if (actor==null || Variant(actor.TypeId)!=index || actor.IsDead() || ExecutionEffects.Disarmed(actor) ||
            (actor.transform.position-root.position).sqrMagnitude>81 || HeldActors.Contains(actor.GetInstanceID())) return;
        if (Begin(id,index,start,false,actor,defense:defense) && BoltNetwork.isServer) PublishCombat(id,index,start,actorId);
    }

    private sealed partial class Playback
    {
        internal DeathType Cause;
        internal VailActor? Enemy;
        private int _enemyKey;
        private Vector3 _arrival;
        private float _entryTime;
        private readonly List<Renderer> _masked=new();
        private readonly List<(Transform Copy,Transform Live)> _bones=new();
        private readonly List<(Transform Bone,Vector3 At,Quaternion Rotation)> _blended=new();
        private readonly List<(Transform Copy,Transform Live,bool Root)> _stunBones=new();
        private Animator? _enemyAnimator;
        private float _enemySpeed;
        private bool _hadDamage;
        private FirstPersonCharacter? _controller;
        private readonly List<InputAction> _disabled=new();
        internal bool Saved => _landed || Countering;
        internal bool Live => _enemyKey!=0;

        internal void Capture(VailActor enemy)
        {
            Enemy=enemy;
            _arrival=enemy.transform.position;
            _enemyKey=enemy.GetInstanceID();
            HeldActors.Add(_enemyKey);
            if (BoltNetwork.isServerOrNotRunning) enemy.SetAllMeleeWeaponsEnabled(false);
            _hadDamage=enemy._damageEnabled;
            if (_hadDamage) enemy.SetDamageEnabled(false);
            _enemyAnimator=enemy.GetAnimator();
            if (_enemyAnimator!=null)
            {
                _enemySpeed=_enemyAnimator.speed;
                _enemyAnimator.speed=0;
            }
        }

        internal void MaskEnemy()
        {
            if (Enemy==null) return;
            var stage=_actor!.Stage;
            var hip=_actor.Hip;
            var parents=new Dictionary<int,Transform> { [stage.GetInstanceID()]=Enemy.transform };
            foreach (var copy in stage.GetComponentsInChildren<Transform>(true))
            {
                if (copy==stage || !parents.TryGetValue(copy.parent.GetInstanceID(),out var parent)) continue;
                var real=parent.Find(copy.name);
                if (real==null) continue;
                parents[copy.GetInstanceID()]=real;
                _bones.Add((copy,real));
                if (copy==hip) _liveHip=real;
                if (Index==15)
                {
                    var body=copy.name=="fingers_ANIM_base";
                    if (body || copy.name.StartsWith("C1:",StringComparison.Ordinal)) _stunBones.Add((copy,real,body));
                }
            }
            foreach (var renderer in Enemy.GetComponentsInChildren<Renderer>(true))
            {
                if (renderer.forceRenderingOff) continue;
                _masked.Add(renderer);
                renderer.forceRenderingOff=true;
            }
        }

        internal void LockPlayer()
        {
            if (!LocalPlayer.FpCharacter.Locked)
            {
                _controller=LocalPlayer.FpCharacter;
                _controller.Locked=true;
            }
            foreach (var key in new[]{GameInput.Actions.Inventory,GameInput.Actions.Jump,GameInput.Actions.PrimaryAction,
                GameInput.Actions.SecondaryAction,GameInput.Actions.Interact,GameInput.Actions.Take})
            {
                var action=GameInput.GetInputActionFromName(key);
                if (action==null || !action.enabled) continue;
                action.Disable();
                _disabled.Add(action);
            }
        }

        internal void ReleasePlayer(bool unloading=false)
        {
            if (_controller!=null) _controller.Locked=false;
            _controller=null;
            foreach (var action in _disabled)
                if (action.actionMap?.enabled!=false) action.Enable();
            _disabled.Clear();
            if (_lethal!=this) return;
            _lethal=null;
            if (unloading || !LocalPlayer.IsInWorld || LocalPlayer.Vitals==null || LocalPlayer.Stats==null) return;
            if (Saved)
            {
                var vitals=LocalPlayer.Vitals;
                var health=vitals.GetMaxHealth()*.15f;
                vitals.SetTargetHealth(health);
                vitals.SetHealth(health);
                _protectedUntil=Time.time+Grace;
                return;
            }
            _finishing=true;
            try
            {
                RLog.Msg($"[{ModMain.ModName}] Returning {Cause} to vanilla death handling.");
                LocalPlayer.Vitals.SetTargetHealth(0);
                LocalPlayer.Vitals.SetHealth(0);
                if (!LocalPlayer.Stats.IsDead() && !LocalPlayer.Stats.IsDying() && !LocalPlayer.Stats.PlayerIsDowned) LocalPlayer.Stats.CheckDeath(Cause);
            }
            finally { _finishing=false; }
        }

        private void StunOnGround(float t)
        {
            if (!_landed)
            {
                _landed=true;
                ReleasePlayer();
                ShowHeld();
                if (_thirdBody!=null && _thirdBody==LocalPlayer.RaceSystem) _thirdBody.SwitchToFirstPerson();
                _thirdBody=null;
                Blackout=0;
                if (Enemy!=null && _hadDamage)
                {
                    Enemy.SetDamageEnabled(true);
                    _hadDamage=false;
                }
                RLog.Msg($"[MoreThanLittleThings] Fingers down. Controls restored. Live actor #{_enemyKey}.");
            }
            _actor!.PoseCreature(36,Hits[Index],0,_player,_origin,t);
            RejoinEnemy(Mathf.SmoothStep(0,1,(t-4.04f)/.56f));
            if (Enemy==null || !BoltNetwork.isServerOrNotRunning) return;
            foreach (var (copy,real,root) in _stunBones)
            {
                if (copy==null || real==null) continue;
                _blended.Add((real,real.localPosition,real.localRotation));
                if (root)
                {
                    real.position=copy.position;
                    real.rotation=copy.rotation;
                }
                else real.localRotation=copy.localRotation;
            }
        }

        private Transform? _liveHip;
        private Vector3[]? _groundPose;
        private Vector3 _floorPoint;
        private float _floorBlend,_riseAt;
        private bool Flopped => Index==13 && (_avoidedImpact || Kicking && _impact>=2);
        private bool LiveOnGround => _liveHip!=null && _liveHip.position.y-Enemy!.transform.position.y<.57f;

        private void CheckLanding()
        {
            var hip=_actor!.Hip;
            if (hip==null || _reversedBottle) return;
            var at=hip.position;
            if (at.y-_origin.y>.75f && _actor.Center.y-_origin.y>.85f) return;
            var floor=Physics.Raycast(at+Vector3.up*.48f,Vector3.down,out var hit,1.55f,
                Construction.Utils.Layers.GroundMask,QueryTriggerInteraction.Ignore) && hit.normal.y>.55f ? hit.point.y : _origin.y;
            if (at.y-floor>.55f && _actor.Center.y-floor>.65f) return;
            _floorPoint=new Vector3(at.x,floor,at.z);
            _groundPose=new Vector3[Points];
        }

        private bool GroundRecovery(float now)
        {
            if (Enemy==null || _actor==null || !Flopped && (_groundPose==null || _floorBlend>=.99f && LiveOnGround)) return false;
            if (_riseAt==0)
            {
                _riseAt=now;
                ShowHeld();
                Blackout=0;
                if (_thirdBody!=null && _thirdBody==LocalPlayer.RaceSystem) _thirdBody.SwitchToFirstPerson();
                _thirdBody=null;
                if (_hadDamage)
                {
                    Enemy.SetDamageEnabled(true);
                    _hadDamage=false;
                }
                if (_groundPose!=null)
                    for (var i=0;i<17;i++) _groundPose[i]=_actor.Wrist(i).position;
                RLog.Msg($"[MoreThanLittleThings] #{Index+1} grounded handoff, live hip low {LiveOnGround}.");
            }
            var t=now-_riseAt;
            if (Flopped)
            {
                _actor.RiseFromFlop(t);
                if (t>1.45f)
                {
                    if (_enemyAnimator!=null) ResumeMotion();
                    MatchEnemy(Mathf.SmoothStep(0,1,(t-1.45f)/.48f));
                }
                return t<1.93f;
            }
            if (LiveOnGround && t<1.38f)
            {
                _floorBlend=Mathf.MoveTowards(_floorBlend,1,Time.deltaTime*3);
                MatchEnemy(_floorBlend);
                return _floorBlend<1;
            }
            var up=Vector3.up;
            var right=_facing*Vector3.right;
            var front=_facing*Vector3.forward;
            var sit=Mathf.SmoothStep(0,1,(t-.42f)/.55f);
            var kneel=Mathf.SmoothStep(0,1,(t-.89f)/.51f);
            var stand=Mathf.SmoothStep(0,1,(t-1.38f)/.65f);
            Vector3 Point(float x,float y,float z) => _floorPoint+right*x+up*y+front*z;
            var hip=Point(.075f*(1-stand),.205f+.263f*kneel+.45f*stand,-.06f*kneel);
            var lean=Quaternion.AngleAxis(24-53*kneel+29*stand,right);
            for (var i=0;i<17;i++)
            {
                var sign=i<11 ? 1 : -1;
                var target=i switch
                {
                    0 => hip,
                    1 => hip+lean*(up*.165f),
                    2 => hip+lean*(up*.39f),
                    3 => hip+lean*(up*.525f),
                    4 => hip+lean*(up*.655f)-front*.068f,
                    5 or 11 => hip+lean*(up*.465f)+right*(sign*.189f),
                    6 or 12 => hip+right*(sign*.34f)+up*.163f,
                    7 or 13 => Vector3.Lerp(Point(sign*.365f,.096f,.206f-.49f*kneel),
                        hip+right*(sign*.27f)-front*.165f-up*.1f,stand),
                    8 or 14 => hip+right*(sign*.105f),
                    9 or 15 => Point(sign*.19f,i==9 ? .38f+.12f*stand : .32f-.21f*kneel+.38f*stand,-.43f+.31f*stand),
                    _ => Point(sign*.205f,.111f+(i==16 ? .127f : .062f)*Mathf.Sin(kneel*Mathf.PI),i==10 ? -.69f+.27f*kneel+.24f*stand : -.61f+.95f*kneel-.23f*stand)
                };
                _recoverPose[i]=Vector3.Lerp(_groundPose![i],target,sit);
            }
            _recoverPose[17]=_recoverPose[4]+(_recoverPose[4]-_recoverPose[3]).normalized*.16f;
            for (var j=0;j<4;j++)
                _recoverPose[18+j]=_recoverPose[7+3*j]-(j%2==0 ? up : front)*.13f;
            _actor.Ground(_recoverPose,_floorPoint.y);
            _actor.Down(_recoverPose);
            if (t>1.9f) MatchEnemy(Mathf.SmoothStep(0,1,(t-1.9f)/.37f));
            return t<2.27f;
        }

        private void ResumeMotion()
        {
            var animator=_enemyAnimator;
            if (_enemyAnimator!=null)
            {
                _enemyAnimator.speed=_enemySpeed;
                _enemyAnimator=null;
            }
            if (Enemy==null || Enemy.IsDead() || !Saved) return;
            if (_groundPose!=null) RecoveringActors.Add(_enemyKey);
            if (!BoltNetwork.isServerOrNotRunning) return;
            Enemy.InterruptCurrentAction(InterruptReason.Critical);
            if (_groundPose!=null)
            {
                Enemy.SetPositionAndRotation(_floorPoint,_facing*Quaternion.Euler(0,180,0));
                if (Enemy._hasInjuredState)
                {
                    Enemy.SetCurrentState(State.Injured);
                    var prone=Sons.Animation.Mae.AnimationParameter.State.InjuredOnBackDying;
                    if (animator!=null && animator.HasState(0,prone.GetNameToHash()))
                        Enemy.PlayAnimationState(prone);
                }
                else Enemy.UpdateStagger(ImpactType.Melee,1f,true,true,true);
                RLog.Msg($"[MoreThanLittleThings] Ground recovery #{Index+1}, injured state {Enemy._hasInjuredState}.");
                return;
            }
            if (!_reversedBottle && !(Index==15 && _landed && !Kicking))
            {
                var knockdown=Index==0;
                Enemy.UpdateStagger(ImpactType.Melee,1f,knockdown,knockdown,true);
            }
        }

        internal void ReleaseActor()
        {
            if (!Live) return;
            RecoveringActors.Remove(_enemyKey);
            HeldActors.Remove(_enemyKey);
            _enemyKey=0;
            if (_enemyAnimator!=null) ResumeMotion();
            if (_hadDamage && Enemy!=null && !Enemy.IsDead()) Enemy.SetDamageEnabled(true);
            foreach (var renderer in _masked)
                if (renderer!=null) renderer.forceRenderingOff=false;
            _masked.Clear();
            if (Enemy==null || Enemy.IsDead()) return;
            if (ExecutionEffects.Disarmed(Enemy)) ExecutionEffects.HideClub(Enemy);
            if (!BoltNetwork.isServerOrNotRunning) return;
            if (_reversedBottle)
            {
                Enemy.IgniteSelf(8);
                Enemy.ForceDeath();
            }
        }
    }
}
