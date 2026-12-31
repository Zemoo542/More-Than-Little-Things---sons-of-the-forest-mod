using System;
using System.Collections.Generic;
using Bolt;
using Construction.Utils;
using RedLoader;
using Sons.Ai.Vail;
using Sons.Animation.Mae;
using Sons.Items.Core;
using TheForest.Utils;
using UnityEngine;
using Object=UnityEngine.Object;

namespace MoreThanLittleThings.Modules;

internal sealed partial class ExecutionPreview
{
    private sealed partial class Playback
    {
        private bool _reversedBottle;
        private Vector3 _clubLanding;

        private void Disarm(bool self)
        {
            var prop=_prop;
            if (prop==null || _actor==null) return;
            if (Index==8 && (_impact>=2 || !prop.Drawn)) return;
            var front=_facing*Vector3.forward;
            var side=_facing*Vector3.right;
            var landing=_actor.Center+side*(Index switch { 9 => -2.7f, 0 => .65f, 8 => 1.14f, _ => -.73f })-front*.35f;
            if (Index==0)
            {
                var path=side*1.16f+front*.21f;
                landing=_origin+path;
                if (Physics.Raycast(_origin+Vector3.up*.45f,path.normalized,out var wall,path.magnitude,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
                    landing=_origin+path.normalized*Mathf.Max(.18f,wall.distance-.23f);
                _clubLanding=landing;
            }
            _reversedBottle=self && Index==8;
            var chest=_reversedBottle ? _actor.Wrist(2) : null;
            var authority=Live && BoltNetwork.isServerOrNotRunning;
            prop.Toss(landing,_origin.y,side,authority ? Enemy : null,chest,Live);
            _prop=null;
        }
    }
}

internal sealed partial class ExecutionEffects
{
    private static readonly List<ExecutionEffects> Flying=new();
    private static readonly List<ClubRace> Clubs=new();
    private static readonly Dictionary<int,List<Renderer>> Lost=new();
    private Vector3 _from,_to,_spin;
    private Quaternion _release,_rest;
    private float _thrown,_duration,_seen;
    private bool _live;
    private Transform? _target;
    private VailActor? _owner;
    internal bool Drawn => _prop.gameObject.activeSelf;
    internal static bool Disarmed(VailActor actor) => Lost.Count>0 && Lost.ContainsKey(actor.GetInstanceID());

    internal static void HideClub(VailActor actor)
    {
        var hidden=Lost[actor.GetInstanceID()];
        foreach (var filter in actor.GetComponentsInChildren<MeshFilter>(true))
        {
            if (filter.sharedMesh==null || !BruteClubModule.IsClub(filter.sharedMesh)) continue;
            var renderer=filter.GetComponent<MeshRenderer>();
            if (renderer==null || renderer.forceRenderingOff) continue;
            renderer.forceRenderingOff=true;
            hidden.Add(renderer);
        }
    }

    private static void ReturnClub(List<Renderer> hidden)
    {
        foreach (var renderer in hidden)
            if (renderer!=null) renderer.forceRenderingOff=false;
    }

    internal void Toss(Vector3 target,float floor,Vector3 side,VailActor? owner,Transform? chest,bool live)
    {
        Extinguish();
        _owner=owner;
        _target=chest;
        _live=live;
        _prop.SetParent(null,true);
        _from=_prop.position;
        _to=target;
        _release=_prop.rotation;
        _spin=side;
        _thrown=_seen=Time.time;
        _duration=chest!=null ? .19f : _index==9 ? .79f : .6f;
        if (chest==null)
        {
            _to.y=floor;
            var normal=Vector3.up;
            if (Physics.Raycast(_to+Vector3.up*1.65f,Vector3.down,out var ground,4f,Layers.GroundMask,QueryTriggerInteraction.Ignore))
            {
                _to=ground.point;
                normal=ground.normal;
            }
            _to+=normal*(_index is 9 or 3 ? .02f : .067f);
            _rest=Quaternion.LookRotation(normal,Vector3.ProjectOnPlane(side,normal));
        }
        else _rest=_release;
        Flying.Add(this);
    }

    private bool AdvanceDrop()
    {
        if (_prop==null) return false;
        var age=Time.time-_thrown;
        var u=Mathf.Clamp01(age/_duration);
        var arc=4.905f*_duration*_duration*u*(1-u);
        if (_target!=null) _to=_target.position;
        _prop.position=Vector3.Lerp(_from,_to,u)+Vector3.up*arc;
        _prop.rotation=Quaternion.AngleAxis((_target!=null || _index==0 ? 0 : 360)*u,_spin)*Quaternion.Slerp(_release,_rest,u);
        if (u<1) return true;
        if (_index==8)
        {
            GameTools.PlayEvent("event:/combat/bottle_smash",_to,.86f);
            if (_owner!=null && _target==null) ForestBehaviours.Ignite(_to,"interrupted execution");
            if (!_live || _target!=null)
            {
                var fire=new GameObject("MTLT interrupted bottle");
                fire.transform.position=_to;
                if (_target!=null) fire.transform.SetParent(_target,true);
                ForestBehaviours.PreviewFlame(fire.transform);
                Object.Destroy(fire,2.8f);
            }
            return false;
        }
        if (_index==0 && _live)
        {
            if (_owner!=null && !_owner.IsDead() && !Disarmed(_owner))
            {
                var id=BruteClubModule.UsesClubAnimation(BruteClubModule.ClubId) ? BruteClubModule.ClubId : SonsSdk.ItemTools.Identifiers.CraftedClub;
                var item=GameTools.SpawnPickup(ItemDatabaseManager.ItemById(id),_to+Vector3.up*.12f,_rest,Vector3.zero);
                if (item!=null)
                {
                    Lost.Add(_owner.GetInstanceID(),new List<Renderer>());
                    _owner.SetAllMeleeWeaponsEnabled(false);
                    Clubs.Add(new ClubRace(_owner,item));
                }
            }
            return false;
        }
        if (_index is 1 or 3 && _owner!=null)
        {
            var id=_index==3 ? SonsSdk.ItemTools.Identifiers.CraftedSpear : SonsSdk.ItemTools.Identifiers.Stick;
            GameTools.SpawnPickup(ItemDatabaseManager.ItemById(id),_to+Vector3.up*.12f,_rest,Vector3.zero);
        }
        if (_index!=9 || age>25f) return false;
        var camera=LocalPlayer.MainCamTr;
        if (camera==null) return false;
        var delta=_to-camera.position;
        if (delta.sqrMagnitude>14*14) return false;
        if (Vector3.Dot(camera.forward,delta.normalized)>.44f) _seen=Time.time;
        return Time.time-_seen<4f;
    }

    private void RemoveDrop()
    {
        if (_prop!=null) Object.Destroy(_prop.gameObject);
        Dispose();
    }

    internal static void UpdateDrops()
    {
        for (var i=Flying.Count-1;i>=0;i--)
        {
            var drop=Flying[i];
            try
            {
                if (drop.AdvanceDrop()) continue;
            }
            catch (Exception e) { RLog.Error($"[{ModMain.ModName}] Dropped weapon failed: {e}"); }
            Flying.RemoveAt(i);
            drop.RemoveDrop();
        }
        for (var i=Clubs.Count-1;i>=0;i--)
        {
            var club=Clubs[i];
            try
            {
                if (club.Update()) continue;
            }
            catch (Exception e) { RLog.Error($"[{ModMain.ModName}] Club recovery failed: {e}"); }
            Clubs.RemoveAt(i);
            club.Restore();
        }
    }

    internal static void RetrieveClubs()
    {
        foreach (var club in Clubs) club.Retrieve();
    }

    internal static void ClearDrops()
    {
        foreach (var drop in Flying) drop.RemoveDrop();
        Flying.Clear();
        foreach (var club in Clubs) club.Restore();
        Clubs.Clear();
        foreach (var hidden in Lost.Values) ReturnClub(hidden);
        Lost.Clear();
    }

    private sealed class ClubRace
    {
        private readonly VailActor _actor;
        private readonly int _actorId;
        private readonly GameObject _item;
        private readonly float _go=Time.time+5.1f;
        private ExecutionRig? _reach;
        private float _bend;
        private bool _taken;
        private readonly Vector3[] _pose=new Vector3[22];
        private readonly Vector3 _spot;
        private bool _moving;
        private bool _wasScared;
        private float _fleeUntil;

        internal ClubRace(VailActor actor,GameObject item)
        {
            _actor=actor;
            _actorId=actor.GetInstanceID();
            _item=item;
            _spot=item.transform.position;
        }

        private void RunTo(Vector3 at,float speed)
        {
            var move=new MoveToParams {
                Speeds=SpeedRangeSet.Convert(speed),StopMinDistance=.36f,StopMaxDistance=.65f,
                MaxPathEndDistance=1.1f,StopIgnoreY=true
            };
            _actor.SetupMoveToWorld(move,at);
        }

        internal bool Update()
        {
            _reach?.Restore();
            if (_actor==null || !_actor.gameObject.activeInHierarchy) return false;
            if (_actor.IsDead()) return true;
            if (_taken) return Time.time<_bend+1.38f;
            if (_fleeUntil>0 || _item==null || !_item.activeInHierarchy || Time.time>_go+9 || _bend>0 && Time.time>=_bend+1.38f)
            {
                if (LocalPlayer.Transform==null || LocalPlayer.FpCharacter==null) return true;
                var distance=Vector3.ProjectOnPlane(_actor.transform.position-LocalPlayer.Transform.position,Vector3.up);
                if (_fleeUntil>0 && (Time.time<_fleeUntil || distance.sqrMagnitude>144)) return true;
                if (_fleeUntil==0) _wasScared=_actor.IsScared();
                var away=distance.normalized;
                if (away.sqrMagnitude<.1f) away=-_actor.transform.forward;
                _fleeUntil=Time.time+3.25f;
                _actor.SetIsScared(true);
                RunTo(_actor.transform.position+away*18,Mathf.Min(LocalPlayer.FpCharacter.RunSpeed*1.12f,8f));
                return true;
            }
            if (Time.time<_go) return true;
            if (!_moving)
            {
                RunTo(_item.transform.position,LocalPlayer.FpCharacter.RunSpeed*.88f);
                _moving=true;
            }
            var offset=_item.transform.position-_actor.transform.position;
            if (Mathf.Abs(offset.y)>.78f || Vector3.ProjectOnPlane(offset,Vector3.up).sqrMagnitude>.76f*.76f ||
                Vector3.Dot(_actor.transform.forward,offset)<-.03f)
            {
                _bend=0;
                return true;
            }
            if (_bend==0)
            {
                _reach??=ExecutionRig.Bind(_actor.transform);
                if (_reach==null)
                {
                    _fleeUntil=Time.time;
                    _wasScared=_actor.IsScared();
                    return true;
                }
                _bend=Time.time;
            }
            return Time.time<_bend+1.38f;
        }

        internal void Retrieve()
        {
            if (_bend==0 || _reach==null || !_reach.Alive || _actor==null || _actor.IsDead() || _fleeUntil>0) return;
            if (!_taken && (_item==null || !_item.activeInHierarchy)) return;
            var t=Time.time-_bend;
            var amount=Mathf.SmoothStep(0,1,t/.69f)*Mathf.SmoothStep(1,0,(t-.84f)/.54f);
            var target=_taken ? _spot : _item.transform.position;
            var ahead=Vector3.ProjectOnPlane(target-_actor.transform.position,Vector3.up).normalized;
            if (ahead.sqrMagnitude<.01f) ahead=_actor.transform.forward;
            var right=Vector3.Cross(Vector3.up,ahead);
            var height=Mathf.Max(.6f,_reach.Point(0).y-target.y);
            for (var j=0;j<17;j++) _pose[j]=_reach.Point(j);
            var low=_pose[0]-Vector3.up*height*.51f-ahead*.07f;
            _pose[0]=low;
            _pose[1]=low+ahead*.16f;
            _pose[2]=low+ahead*.35f+Vector3.up*.026f;
            _pose[3]=low+ahead*.53f+Vector3.up*.041f;
            _pose[4]=_pose[3]+ahead*.11f;
            _pose[17]=_pose[4]+ahead*.1f;
            for (var side=0;side<2;side++)
            {
                var h=7+6*side;
                var s=side==0 ? -1 : 1;
                _pose[h-2]=_pose[2]+right*(s*.19f);
                _pose[h-1]=_pose[h-2]+right*(s*.14f)-Vector3.up*.23f;
                _pose[h]=side==0 ? _pose[9]-right*.13f+Vector3.up*.12f : target+Vector3.up*.08f;
                _pose[h+1]=low+right*(s*.12f);
                _pose[h+2]+=ahead*.25f+right*(s*.11f);
                _pose[18+side*2]=_pose[h]-Vector3.up*.13f;
                _pose[19+side*2]=_pose[h+3]+ahead*.18f;
            }
            _reach.RightHold=1;
            _reach.Apply(_pose,paired:true);
            _reach.BlendPose(amount);
            if (_taken || t<.68f || t>.85f || (_reach.Point(13)-target).sqrMagnitude>.24f*.24f) return;
            _taken=true;
            var entity=_item.GetComponent<BoltEntity>();
            if (BoltNetwork.isRunning && entity!=null && entity.isAttached) BoltNetwork.Destroy(_item);
            else Object.Destroy(_item);
            if (Lost.Remove(_actor.GetInstanceID(),out var hidden)) ReturnClub(hidden);
        }

        internal void Restore()
        {
            _reach?.Restore();
            if (_actor!=null && _fleeUntil>0) _actor.SetIsScared(_wasScared);
            if (Lost.Remove(_actorId,out var hidden)) ReturnClub(hidden);
        }
    }
}
