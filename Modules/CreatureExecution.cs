using System;
using System.Collections.Generic;
using RedLoader;
using Sons.Ai.Vail;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
using static Sons.Ai.Vail.VailActorTypeId;

namespace MoreThanLittleThings.Modules;

internal sealed class CreatureExecution : IDisposable
{
    private readonly record struct Move(int Frame,string Name,float Start,float Speed,bool Loop=false);
    private readonly record struct Scene(string Rig,string Pivot,string Face,string[] Feet,Move[] Moves);
    private static readonly Dictionary<VailActorTypeId,Scene> Scenes = new()
    {
        [Holey] = new("HoleyRenderRig","hips_C0_hips_jnt","spine_C0_3_jnt",
            new[] {"foot_C0_ball_jnt","foot_L0_ball_jnt","foot_R0_ball_jnt"},
            new Move[] { new(-68,"HoleyChargeAttackIntro",1.08f,1f),new(-37,"HoleyChargeAttack",0f,.92f,true),new(22,"HoleyChargeAttackOutro",0.13f,.82f),new(46,"HoleyBellyFlop5m",.08f,.85f) }),
        [John2] = new("CaterpillarMutantRenderRig","spine_C0_0_jnt","frontNeck_C0_1_jnt",
            new[] {"backNeck_C0_1_jnt","backArm_R0_end_jnt","backArm_L0_1_jnt"},
            new Move[] { new(-62,"CaterpillarMutantWalkForward",0.24f,.94f,true),new(-2,"CaterpillarMutantAttackA",0.12f,.83f) }),
        [Fingers] = new("fingers_ANIM_base","C1:Hips_ANIM","C1:Head_ANIM",
            new[] {"C1:LeftFoot_ANIM","C1:RightFoot_ANIM"},
            new Move[] { new(-64,"runFastForward2",0f,0.91f,true),new(0,"FingersJumpAttack",0.48f,1.05f) }),
        [Twins] = new("TwinsAnimBase","C1:C_root_SC","C1:C_headB0_SC",
            new[] {"C1:L_foot00_SC","C1:R_foot00_SC","C1:R_handB00_SC","C1:L_handB00_SC"},
            new Move[] { new(-65,"RunForwardFast",0.25f,.83f,true),new(-15,"TwinsWalkBackwardFast",0.12f,.71f,true),new(60,"TwinsWalkForwardFast",0.16f,.62f,true),new(177,"TwinsWalkBackwardFast",.12f,.76f,true),new(211,"TwinsWalkForwardFast",.12f,.65f,true) }),
        [Armsy] = new("ArmsyRenderRig","Hips_C0_0_jnt","Neck_C0_head_jnt",
            new[] {"Leg_L0_foot_jnt","leg_L1_foot_jnt","Leg_R0_foot_jnt","Leg_R1_foot_jnt"},
            new Move[] { new(-57,"ArmsyRunForward",0f,.91f,true),new(-2,"ArmsyAttackLunge",.21f,.91f) }),
        [CreepyVirginia] = new("VirginiaCreepyRenderRig","Hips_C0_0_jnt","Neck_C0_head_jnt",
            new[] {"Foot_L0_ball_jnt","Foot_R0_ball_jnt","Foot_L1_ball_jnt","Foot_R1_ball_jnt","Foot_L2_ball_jnt","Foot_R2_ball_jnt"},
            new Move[] { new(-69,"VirginiaCreepyRunFast",0f,.88f,true),new(-17,"VirginiaCreepyAttackJumpClose",.19f,.95f) }),
        [Legsy] = new("AntlersRenderRig","hips_C0_hips_jnt","HipsUpper_C0_0_jnt",
            new[] {"arm_L0_end_jnt","arm_R0_end_jnt","arm_L2_end_jnt","arm_R2_end_jnt"},
            new Move[] { new(-76,"AntlersWalk",.13f,1.04f,true),new(-19,"AntlersAttackRight",.12f,.91f) }),
    };

    internal static string? PathFor(VailActorTypeId type) => Scenes.TryGetValue(type,out var scene) ? "VisualRoot/"+scene.Rig : null;
    private readonly Dictionary<string,Transform> _bones = new();
    private PlayableGraph _graph;
    private PlayableHandle _mixer;
    private readonly PlayableHandle[] _inputs;
    private readonly float[] _lengths;
    private readonly Dictionary<Transform,Quaternion> _adjusted=new();
    private readonly Transform _body;
    private readonly Transform _pivot;
    private readonly Transform _face;
    private readonly Transform[] _feet;
    private readonly Move[] _moves;
    private readonly VailActorTypeId _type;
    private readonly Quaternion _rest;
    private readonly Vector3 _origin;
    private readonly Vector3 _forward;
    private readonly Vector3 _right;
    private readonly float _leadRate;
    private readonly float _rate;
    private float _baseY;
    private float _lastFrame=float.NegativeInfinity;
    private float _lastTime=float.NegativeInfinity;
    private float _longestFrame;
    private int _slowFrames;
    private int _frames;
    private readonly List<(Transform A,Transform B,float Radius)> _limbs=new();
    internal Vector3 Center => _pivot.position;
    internal Vector3 Face => _face.position;
    internal Vector3 Impact { get; private set; }

    internal CreatureExecution(VailActorTypeId type,Transform stage,Transform prefab,float leadRate,float rate)
    {
        _type=type;
        _leadRate=leadRate;
        _rate=rate;
        var scene=Scenes[type];
        _moves=scene.Moves;
        var path=PathFor(type)!;
        _body=stage.Find(path);
        _rest=_body.rotation;
        _origin=stage.position;
        _forward=stage.forward;
        _right=stage.right;
        var animator=prefab.Find(path).GetComponent<Animator>();
        var clips=new Dictionary<string,AnimationClip>();
        foreach (var clip in animator.runtimeAnimatorController.animationClips)
            if (clip!=null) clips[clip.name]=clip;
        foreach (var joint in _body.GetComponentsInChildren<Transform>(true))
            _bones.TryAdd(joint.name,joint);
        if (type!=Twins)
        {
            foreach (var (name,bone) in _bones)
            {
                if (bone==_body || name.Contains("finger",StringComparison.OrdinalIgnoreCase)) continue;
                if (name.EndsWith("_jnt") || name.EndsWith("_ANIM") || name is "Root" or "C1:joints")
                    _skeleton.Add((bone,bone.localPosition,bone.localRotation));
            }
        }
        _pivot=_bones[scene.Pivot];
        _face=_bones[scene.Face];
        _feet=Array.ConvertAll(scene.Feet,name=>_bones[name]);
        if (type!=Holey)
        {
            foreach (var joint in _bones.Values)
            {
                var parent=joint.parent;
                if (joint==_body || parent==_body || parent==null) continue;
                var span=(joint.position-parent.position).magnitude;
                if (span<.105f || span>1.25f) continue;
                var name=joint.name.ToLowerInvariant();
                if (name.Contains("spine") || name.Contains("neck") || name.Contains("head") || name.Contains("hips"))
                    _limbs.Add((parent,joint,type is Armsy or Legsy ? .43f : .31f));
                else if (name.Contains("arm") || name.Contains("leg") || name.Contains("hand") || name.Contains("foot"))
                    _limbs.Add((parent,joint,.16f));
            }
        }
        var target=_body.gameObject.AddComponent<Animator>();
        target.avatar=animator.avatar;
        target.applyRootMotion=false;
        target.fireEvents=false;
        target.cullingMode=AnimatorCullingMode.AlwaysAnimate;
        _inputs=new PlayableHandle[_moves.Length];
        _lengths=new float[_moves.Length];
        _graph=PlayableGraph.Create("MTLT "+type);
        var ready=false;
        try
        {
            _graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            var output=AnimationPlayableOutput.Create(_graph,"Execution",target).GetHandle();
            _mixer=AnimationMixerPlayable.Create(_graph,_moves.Length).GetHandle();
            for (var i=0;i<_moves.Length;i++)
            {
                var clip=clips[_moves[i].Name];
                _lengths[i]=clip.length;
                var handle=AnimationClipPlayable.Create(_graph,clip).GetHandle();
                handle.SetSpeed(0);
                _inputs[i]=handle;
                if (!_graph.ConnectInternal(handle,0,_mixer,i))
                    throw new InvalidOperationException($"Could not connect {type} clip {clip.name}.");
            }
            output.SetSourcePlayable(_mixer,0);
            output.SetWeight(1);
            _graph.Play();
            var probe=0;
            var start=_moves[probe].Frame;
            Animate(start);
            var before=new Dictionary<Transform,Quaternion>();
            foreach (var bone in _bones.Values)
                if (bone!=_body) before.Add(bone,bone.localRotation);
            Animate(start+(_moves[probe+1].Frame-start)*.23f);
            var moving=0;
            foreach (var (bone,rotation) in before)
                if (Quaternion.Angle(rotation,bone.localRotation)>.5f) moving++;
            if (moving<2) throw new InvalidOperationException($"{type} failed motion check on {_moves[probe].Name} ({moving} moving joints).");
            RLog.Msg($"[MoreThanLittleThings] {type}: {moving} moving joints before contact correction, {_moves.Length} segments.");
            ready=true;
        }
        finally
        {
            if (!ready) Dispose();
        }
    }

    public void Dispose()
    {
        if (_frames>0)
            RLog.Msg($"[MoreThanLittleThings] {_type}: {_frames} frames, {_slowFrames} above 50 ms, longest {_longestFrame*1000:F1} ms.");
        if (_graph.IsValid()) _graph.Destroy();
    }

    private float Seconds(float frame) => (frame-1)/(frame<1 ? _leadRate : _rate);

    internal Vector3 ClearView(Vector3 eye)
    {
        var offset=0f;
        if (_type==Holey)
        {
            if (_lastFrame>=58) return eye;
            void Include(Vector3 point,float radius)
            {
                var depth=Vector3.Dot(point-eye,_forward)+radius;
                var fade=Mathf.SmoothStep(1,0,(Mathf.Abs(point.y-eye.y)-radius)/.79f);
                offset=Mathf.Max(offset,depth*fade);
            }
            Include(Center,1.2f);
            Include(_bones["spine_C0_1_jnt"].position,1.31f);
            Include(_bones["spine_C0_2_jnt"].position,1.36f);
            Include(_bones["upperBody_C0_0_jnt"].position,1.41f);
            Include(_bones["leg_C0_0_jnt"].position,.69f);
            Include(_bones["leg_C0_3_jnt"].position,.58f);
            Include(_bones["leg_L0_3_jnt"].position,.55f);
            Include(_bones["leg_R0_3_jnt"].position,.55f);
            foreach (var foot in _feet) Include(foot.position,.48f);
            return eye+_forward*offset;
        }
        foreach (var (a,b,radius) in _limbs)
        {
            var start=a.position;
            var line=b.position-start;
            var delta=eye-start;
            var cross=line-_forward*Vector3.Dot(line,_forward);
            var span=cross.sqrMagnitude;
            var t=span>.00001f ? Mathf.Clamp01(Vector3.Dot(delta,cross)/span) : 0;
            var gap=delta-line*t;
            var depth=Vector3.Dot(gap,_forward);
            var d2=(gap-depth*_forward).sqrMagnitude;
            if (d2>=radius*radius) continue;
            var reach=Mathf.Sqrt(radius*radius-d2);
            if (depth< -reach-.08f) continue;
            offset=Mathf.Max(offset,reach-depth);
        }
        return eye+_forward*offset;
    }

    private void Animate(float frame)
    {
        var current=0;
        while (current+1<_moves.Length && frame>=_moves[current+1].Frame) current++;
        var blend=current==0 ? 1f : Mathf.SmoothStep(0,1,(Seconds(frame)-Seconds(_moves[current].Frame))/.24f);
        for (var i=0;i<_moves.Length;i++)
        {
            var weight=i==current ? blend : i==current-1 ? 1-blend : 0;
            _mixer.SetInputWeight(i,weight);
            if (weight<=0) continue;
            var m=_moves[i];
            var time=m.Start+Mathf.Max(0,Seconds(frame)-Seconds(m.Frame))*m.Speed;
            _inputs[i].SetTime(m.Loop ? Mathf.Repeat(time,_lengths[i]) : Mathf.Min(time,_lengths[i]-.001f));
        }
        _graph.Evaluate(0);
    }

    private Vector3 _flopCenter;
    private Quaternion _flopRotation;
    private readonly List<(Transform Bone,Vector3 Offset,Quaternion Rotation)> _flopPose=new();

    internal void RiseFromFlop(float t)
    {
        if (t==0)
        {
            _flopCenter=Center;
            _flopRotation=_body.rotation;
            foreach (var (bone,_,_) in _skeleton) _flopPose.Add((bone,bone.localPosition,bone.localRotation));
        }
        var lift=Mathf.SmoothStep(0,1,(t-.23f)/1.22f);
        var last=_inputs.Length-1;
        for (var i=0;i<=last;i++) _mixer.SetInputWeight(i,i==last ? 1 : 0);
        _inputs[last].SetTime(Mathf.Lerp(_lengths[last]*.62f,_lengths[last]-.001f,Mathf.Clamp01((t-.15f)/1.42f)));
        _graph.Evaluate(0);
        _body.rotation=Quaternion.Slerp(_flopRotation,_rest,lift);
        foreach (var (bone,offset,rotation) in _flopPose)
        {
            bone.localPosition=Vector3.Lerp(offset,bone.localPosition,lift);
            bone.localRotation=Quaternion.Slerp(rotation,bone.localRotation,lift);
        }
        var low=float.PositiveInfinity;
        foreach (var foot in _feet) low=Mathf.Min(low,foot.position.y);
        var floor=_origin.y;
        if (Physics.Raycast(_flopCenter+Vector3.up,Vector3.down,out var ground,3.4f,Construction.Utils.Layers.GroundMask,QueryTriggerInteraction.Ignore))
            floor=ground.point.y;
        var goal=_flopCenter-_forward*(.48f*lift);
        goal.y=Mathf.Lerp(_flopCenter.y,Mathf.Max(_flopCenter.y,floor+.09f+Center.y-low),Mathf.SmoothStep(0,1,lift*3));
        _body.position+=goal-Center;
    }

    private void Turn(Transform joint,Quaternion rotation)
    {
        _adjusted.TryAdd(joint,joint.localRotation);
        joint.rotation=rotation*joint.rotation;
    }

    private void Reach(string top,string end,Vector3 point,float amount)
    {
        if (amount<=0) return;
        var start=_bones[top];
        var tip=_bones[end];
        var endPosition=tip.position;
        var origin=start.position;
        var target=Vector3.Lerp(endPosition,point,amount);
        var axis=endPosition-origin;
        var aim=target-origin;
        if (axis.sqrMagnitude>.001f && aim.sqrMagnitude>.001f)
            Turn(start,Quaternion.FromToRotation(axis,aim));
        for (var iteration=0;iteration<3;iteration++)
        {
            endPosition=tip.position;
            if ((endPosition-target).sqrMagnitude<=.0009f) break;
            for (var joint=tip.parent;joint!=null && joint!=_body;joint=joint.parent)
            {
                var pivot=joint.position;
                var from=endPosition-pivot;
                var to=target-pivot;
                if (from.sqrMagnitude>.00001f && to.sqrMagnitude>.00001f)
                {
                    var rotation=Quaternion.RotateTowards(Quaternion.identity,Quaternion.FromToRotation(from,to),28f);
                    Turn(joint,rotation);
                    endPosition=_type==Twins ? tip.position : pivot+rotation*from;
                }
                if (joint==start) break;
            }
        }
    }

    private readonly List<(Transform Bone,Vector3 Offset,Quaternion Rotation)> _skeleton=new();
    private readonly List<(Transform Bone,Quaternion Rotation)> _incoming=new();

    private readonly Dictionary<string,(Vector3 Axis,Vector3 Bend)> _poles=new();
    private float _bendStep;

    private void Limb(string upper,string hinge,string end,Vector3 target,Vector3 pole)
    {
        var root=_bones[upper];
        var joint=_bones[hinge];
        var tip=_bones[end];
        var a=joint.position-root.position;
        var b=tip.position-joint.position;
        var lengthA=a.magnitude;
        var lengthB=b.magnitude;
        var ray=target-root.position;
        var distance=Mathf.Clamp(ray.magnitude,Mathf.Abs(lengthA-lengthB)+.004f,lengthA+lengthB-.004f);
        var axis=ray.normalized;
        var bend=Vector3.ProjectOnPlane(pole,axis);
        if (_poles.TryGetValue(upper,out var old))
        {
            var last=Quaternion.FromToRotation(old.Axis,axis)*old.Bend;
            var angle=bend.sqrMagnitude<.004f ? 0 : Vector3.SignedAngle(last,bend,axis);
            bend=Quaternion.AngleAxis(Mathf.Clamp(angle,-_bendStep,_bendStep),axis)*last;
        }
        if (bend.sqrMagnitude<.0001f) bend=Vector3.Cross(axis,_right);
        bend=Vector3.ProjectOnPlane(bend,axis).normalized;
        _poles[upper]=(axis,bend);
        var along=(lengthA*lengthA-lengthB*lengthB+distance*distance)/(2*distance);
        var arc=Mathf.Sqrt(Mathf.Max(0,lengthA*lengthA-along*along));
        var first=axis*along+bend*arc;
        Turn(root,Quaternion.FromToRotation(a,first));
        Turn(joint,Quaternion.FromToRotation(tip.position-joint.position,axis*distance-first));
    }

    private static float Sweep(float t,float a,float b,float c1=0,float c2=1)
    {
        var u=Mathf.Clamp01((t-a)/(b-a));
        var v=1-u;
        return 3*v*v*u*c1+3*v*u*u*c2+u*u*u;
    }

    internal static float LegsyTurn(float t) => Sweep(t,68,116,.045f,.56f);

    private static float JohnLift(float t) => Sweep(t,29,85,.13f,.93f);
    private static float JohnDrop(float t) => Sweep(t,105,133,.015f,.29f);
    private static float JohnArc(float t) =>
        (22+61*JohnLift(t)+22*Sweep(t,79,107,.19f,.99f)-102*JohnDrop(t))* .017453293f;

    internal static void Carry(VailActorTypeId type,float t,Vector3[] p,Vector3 origin,Quaternion facing)
    {
        float Ease(float a,float b) => Sweep(t,a,b);
        var up=Vector3.up;
        var right=facing*Vector3.right;
        var forward=facing*Vector3.forward;
        var hip=p[0];
        if (type==John2 && t>=24)
        {
            var lift=JohnLift(t);
            var slam=JohnDrop(t);
            var stretch=Ease(77,106)*(1-slam);
            var angle=JohnArc(t);
            var reach=3.02f+.28f*lift+.078f*stretch-.48f*slam;
            var anchor=origin+forward*(3.61f-reach*Mathf.Cos(angle)-.72f-.52f*slam)
                +up*(.17f+reach*Mathf.Sin(angle)-.068f*slam)+right*(.05f*Mathf.Sin(t*.134f));
            var pivot=(p[5]+p[11])*.5f;
            var shift=(anchor-pivot)*Ease(24,43);
            var trail=JohnArc(t)-JohnArc(t-5);
            var swing=Quaternion.AngleAxis(23*trail-11*stretch,right)*Quaternion.AngleAxis(7*stretch*Mathf.Sin(t*.126f),forward);
            var settle=Ease(133,144);
            shift.y*=1-settle;
            for (var i=0;i<p.Length;i++)
            {
                var loose=i is 7 or 13 or 10 or 16 or 18 or 19 or 20 or 21;
                var lag=loose ? .23f*trail : 0;
                p[i]=pivot+shift+swing*(p[i]-pivot)+forward*lag;
            }
        }
        if (type==Legsy && t>=19 && t<73)
        {
            var hit=Ease(19,23)*(1-Ease(23,35));
            var thud=Ease(38,44)*(1-Ease(44,53));
            var drag=Ease(47,60)*(1-Ease(61,73));
            var swivel=Quaternion.AngleAxis(-16*hit+6*thud,forward);
            for (var i=0;i<p.Length;i++)
            {
                var foot=i is 10 or 16 or 19 or 21;
                var knee=i is 9 or 15;
                var lead=foot ? 1 : knee ? .84f : .54f;
                var shift=forward*(.25f*drag*lead)-right*(hit*(foot ? .19f : .055f));
                if (!foot && !knee) shift-=up*(.085f*thud);
                p[i]=hip+swivel*(p[i]-hip)+shift;
                p[i].y=Mathf.Max(origin.y+.075f,p[i].y);
            }
        }
        if (type==Legsy && t>=61)
        {
            var grip=Ease(61,76);
            var turn=LegsyTurn(t);
            var angle=turn*3.14159265f;
            var crest=Mathf.Sin(angle);
            var recoil=Ease(116,120)*(1-Ease(120,128));
            var pivot=(p[10]+p[16])*.5f;
            var center=origin+right*(-.11f+.16f*crest)+forward*(1.05f-1.06f*Mathf.Cos(angle))
                +up*(.32f+2.24f*crest-.18f*turn+.105f*recoil);
            var tighten=Ease(68,89);
            var axis=Quaternion.AngleAxis(180*turn,right);
            var trailing=Quaternion.AngleAxis(-13*crest-4*recoil,right);
            for (var i=0;i<p.Length;i++)
            {
                var q=p[i]-pivot;
                if (i is 9 or 15) q.y=Mathf.Lerp(q.y,-.04f,tighten);
                else if (i is not (10 or 16 or 19 or 21)) q.y+=.21f*tighten;
                if (i is 6 or 7 or 12 or 13 or 18 or 20)
                    q+=forward*(.21f*crest)-up*(.19f*crest);
                if (i is not (8 or 9 or 10 or 14 or 15 or 16 or 19 or 21)) q=trailing*q;
                p[i]=Vector3.Lerp(p[i],center+axis*q,grip);
            }
        }
        if (type==Armsy)
        {
            float Blow(float at) => Ease(at-1,at+2)*(1-Ease(at+2,at+10));
            var sweep=Ease(15,31)*(1-Ease(31,49));
            var a=Blow(67);
            var b=Blow(86);
            var finish=Blow(118);
            var turn=Quaternion.AngleAxis(32*sweep+7*(a-b),up)*Quaternion.AngleAxis(14*(a-b),forward);
            for (var i=0;i<p.Length;i++)
            {
                var reaction=i is 3 or 4 or 17 ? 1 : .32f;
                p[i]=hip+turn*(p[i]-hip)+right*(.24f*sweep+reaction*.088f*(a-b))-up*(.04f*finish);
                if (i is 9 or 10 or 15 or 16 or 19 or 21) p[i]+=up*(.27f*sweep+.15f*finish);
            }
        }
        if (type==CreepyVirginia)
        {
            var spin=Sweep(t,46,90,.05f,.91f);
            var lift=Ease(45,68)*(1-Sweep(t,76,90,.06f,.53f));
            var whip=Quaternion.AngleAxis(164*spin,up);
            var pivot=origin-forward*.23f;
            var shock=Ease(89,93)*(1-Ease(93,98))+Ease(125,128)*(1-Ease(128,136));
            for (var i=0;i<p.Length;i++)
            {
                var loose=i is 6 or 7 or 12 or 13 or 18 or 20;
                var trail=Quaternion.AngleAxis((loose ? -27 : -9)*lift,up);
                p[i]=pivot+whip*(hip-pivot+trail*(p[i]-hip))+up*((loose ? .29f : .48f)*lift+.07f*shock);
            }
        }
    }

    internal float EscapeTime=-1;
    internal float Struggle;
    private Vector3 _lastGrip;

    private void Direct(float t,int[] hits,int nearest,ExecutionRig player,Vector3 contact,float dt)
    {
        _bendStep=550f*Mathf.Clamp(EscapeTime>=0 || Struggle!=0 ? Time.deltaTime : dt,0,.08f);
        var forward=_forward;
        var right=_right;
        var up=Vector3.up;
        float Ease(float a,float b) => Sweep(t,a,b);
        float Hold(float a,float b,float c,float d) => Ease(a,b)*(1-Ease(c,d));
        float Flight(float a,float b)
        {
            var u=Mathf.Clamp01((t-a)/(b-a));
            return 4*u*(1-u);
        }
        Vector3 P(string name) => _bones[name].position;
        Vector3 Mid(string a,string b) => (P(a)+P(b))*.5f;
        var (blendStart,blendEnd)=_type switch
        {
            Holey => (38,58),
            John2 => (-8,16),
            Fingers => (-7,13),
            Armsy => (-5,16),
            CreepyVirginia => (-21,-6),
            Legsy => (-15,5),
            _ => throw new InvalidOperationException($"No movement for {_type}.")
        };
        var control=Ease(blendStart,blendEnd);
        var distance=_type switch
        {
            Holey => 8.8f-7.48f*Sweep(t,-68,21,.11f,.76f)+.28f*Ease(22,43),
            John2 => 4.42f-2.26f*Sweep(t,-62,14,.27f,.96f),
            Fingers => 5.5f-4.65f*Mathf.Clamp01((t+64)/86),
            Armsy => 5.5f-4.58f*Sweep(t,-57,21,.24f,.88f),
            CreepyVirginia => 5.4f-4.6f*Sweep(t,-69,26,.23f,.82f),
            _ => 4.18f-2.96f*Sweep(t,-76,22,.31f,.85f)
        };
        var at=_origin-forward*distance;
        var floor=_origin.y;
        if (Physics.Raycast(at+up*1.6f,Vector3.down,out var ground,3.4f,Construction.Utils.Layers.GroundMask,QueryTriggerInteraction.Ignore) && ground.normal.y>.55f)
            floor=ground.point.y;
        Vector3 Stage(float x,float y,float z) => _origin+right*x+up*(floor-_origin.y+y)-forward*z;
        void Root(Vector3 position,float pitch,float yaw,float roll)
        {
            _body.rotation=Quaternion.AngleAxis(yaw,up)*Quaternion.AngleAxis(pitch,right)*Quaternion.AngleAxis(roll,forward)*_rest;
            _body.position+=position-Center;
        }
        void Rotate(string name,float pitch,float yaw,float roll)
        {
            var joint=_bones[name];
            Turn(joint,Quaternion.AngleAxis(yaw,up)*Quaternion.AngleAxis(pitch,right)*Quaternion.AngleAxis(roll,forward));
        }
        if (control<1)
        {
            _body.rotation=_rest;
            Animate(t);
            var low=float.PositiveInfinity;
            foreach (var foot in _feet) low=Mathf.Min(low,foot.position.y);
            at.y=floor+Center.y-low+.075f;
            if (dt>=0 && dt<.2f) at.y=Mathf.MoveTowards(_baseY,at.y,2.8f*dt);
            _baseY=at.y;
            _body.position+=at-Center;
            if (_type==Holey && nearest==0)
            {
                var point=P("spine_C0_1_jnt")+forward*.84f;
                var offset=contact-point;
                offset.y=Mathf.Clamp(offset.y,-.16f,.07f);
                _body.position+=offset*Hold(13,21,23,35);
                Impact=P("spine_C0_1_jnt")+forward*.84f;
            }
            if (control<=0) return;
        }
        var from=Center;
        if (control<1 || _lastFrame<blendEnd)
        {
            _incoming.Clear();
            foreach (var (bone,offset,rotation) in _skeleton)
            {
                if (control<1) _incoming.Add((bone,bone.localRotation));
                bone.localRotation=rotation;
                bone.localPosition=control<1 ? Vector3.Lerp(bone.localPosition,offset,control) : offset;
            }
        }
        var d=t-hits[nearest];
        var breath=Mathf.Sin(t*.089f+.31f)+Struggle*.75f;
        var sway=Mathf.Sin(t*.127f)-Struggle*.83f;
        var shoulders=(player.Point(5)+player.Point(11))*.5f;
        var legs=(player.Point(10)+player.Point(16))*.5f;
        var side=nearest%2==0 ? 1f : -1f;
        switch (_type)
        {
            case Holey:
            {
                var load=Hold(38,51,53,59);
                var takeoff=Sweep(t,55,78,.21f,.98f);
                var dive=Sweep(t,56,82,.09f,.95f);
                var fall=Ease(60,87);
                var squash=Hold(86.6f,90,91,105);
                var spread=Ease(86.7f,90);
                var rebound=Hold(91,99,100,118);
                var hip=player.Point(0);
                var line=Vector3.ProjectOnPlane(shoulders-hip,up);
                var heading=Vector3.SignedAngle(forward,line,up)*dive;
                var depth=Vector3.Lerp(hip,shoulders,.30f);
                var start=Stage(.04f*load,0,1.34f+.26f*load);
                var pos=Vector3.Lerp(start,depth,takeoff);
                pos.y=Mathf.Lerp(floor+1.57f-.29f*load,floor+1.068f,fall)+1.38f*Flight(56,87)-.143f*squash-.045f*spread+.052f*rebound;
                Root(pos,12*load+87*dive+3*squash-rebound,heading,-6*load+8*Flight(55,83));
                Rotate("spine_C0_0_jnt",9*Hold(42,53,54,64)-13*Hold(55,67,69,81)+2*rebound,2*sway*(1-dive),0);
                Rotate("spine_C0_2_jnt",-8*Hold(47,57,63,79)+3*Hold(83,90,91,100),0,1.5f*breath);
                Rotate("leg_C0_0_jnt",-24*Hold(56,70,79,92),0,0);
                Rotate("leg_C0_3_jnt",47*Hold(58,74,83,96),0,0);
                Rotate("leg_L0_0_jnt",-37*Hold(54,68,76,94),0,-13*dive);
                Rotate("leg_R0_0_jnt",-31*Hold(57,72,81,98),0,15*dive);
                var axis=(P("upperBody_C0_0_jnt")-Center).normalized;
                var offset=Vector3.ProjectOnPlane(contact-Center-axis*.16f,up);
                _body.position+=Vector3.ClampMagnitude(offset,.35f)*Ease(62,87);
                Impact=Center+axis*.16f-up*.946f;
                if (_lastFrame<87 && t>=87)
                {
                    var alongShoulders=Vector3.Dot(shoulders-Center,axis);
                    var alongHips=Vector3.Dot(hip-Center,axis);
                    RLog.Msg($"[MoreThanLittleThings] Holey landing along torso (m): hip {alongHips:F2}, shoulders {alongShoulders:F2}, head {Vector3.Dot(player.Head.position-Center,axis):F2}, belly clearance {Impact.y-player.Chest.y:F2}.");
                }
                break;
            }
            case John2:
            {
                var lift=JohnLift(t);
                var slam=JohnDrop(t);
                var drop=Hold(128,134,138,154);
                var strain=Hold(66,81,106,126);
                var wind=Hold(77,106,107,130);
                var whip=Hold(113,129,132,145);
                var hold=Hold(5,23,139,157);
                var arc=Flight(30,87);
                _body.rotation=Quaternion.AngleAxis(9*arc+5*breath,up)*Quaternion.AngleAxis(-46*lift+56*slam+7*drop,right)*Quaternion.AngleAxis(-6*sway,forward)*_rest;
                Rotate("backSpine_C0_1_jnt",15*lift-16*Sweep(t,105,131,.1f,.57f)-19*wind+14*whip-10*Struggle,7*breath,3*strain+6*Struggle);
                Rotate("frontSpine_C0_0_jnt",10*Hold(12,23,28,46)-19*lift+23*slam-13*wind+21*whip,8*sway,-8*arc);
                Rotate("frontSpine_C0_2_jnt",16*lift+18*drop+13*Struggle-26*Hold(87,108,113,129),-9*breath,6*arc);
                Rotate("frontNeck_C0_0_jnt",12*strain-15*drop-12*Struggle,7*sway,5*Struggle);
                var front=Mid("arm_L0_0_jnt","arm_R0_0_jnt");
                var grip=shoulders-forward*(.72f-.087f*Struggle+.035f*arc-.065f*slam)+up*(.14f+.19f*slam-.075f*drop+.41f*Ease(141,177));
                var peel=Sweep(EscapeTime,.13f,.37f);
                var loosen=Sweep(EscapeTime,.27f,1.22f,.12f,.94f);
                if (EscapeTime<0) _lastGrip=grip;
                else
                {
                    grip=Vector3.Lerp(_lastGrip,Stage(-.22f,1.27f,1.64f),loosen);
                    grip+=right*(.23f*peel*(1-loosen))+up*(.115f*Mathf.Sin(peel*Mathf.PI));
                    Rotate("frontSpine_C0_0_jnt",19*loosen,11*peel,8*peel);
                    Rotate("frontNeck_C0_0_jnt",-18*peel+23*loosen,9*peel,-8*peel);
                }
                var back=P("backNeck_C0_1_jnt");
                var axis=front-back;
                var h=Mathf.Clamp(grip.y-floor-.31f,.08f,axis.magnitude-.002f);
                var acrossTop=Hold(58,80,114,129)*(1-loosen);
                var run=Mathf.Sqrt(Mathf.Max(.01f,axis.sqrMagnitude-h*h));
                var flat=forward*Mathf.Lerp(run,axis.magnitude*Mathf.Cos(JohnArc(t)),acrossTop);
                var bend=Quaternion.FromToRotation(axis,flat+up*h);
                _body.rotation=bend*_body.rotation;
                _body.position+=grip-Mid("arm_L0_0_jnt","arm_R0_0_jnt");
                var plant=P("backArm_R0_end_jnt");
                plant.y=floor+.075f;
                Limb("backArm_R0_0_jnt","backArm_R0_1_jnt","backArm_R0_end_jnt",plant,right-forward*.2f);
                Rotate("backArm_L0_0_jnt",12*arc-17*drop,8*sway,-9*strain);
                var open=.47f*(1-hold);
                Limb("arm_L0_0_jnt","arm_L0_1_jnt","arm_L0_end_jnt",Vector3.Lerp(player.Point(11)-right*open+up*(open*.42f),grip-right*.57f+forward*.32f-up*.24f,peel),-right-up*.45f);
                Limb("arm_R0_0_jnt","arm_R0_1_jnt","arm_R0_end_jnt",Vector3.Lerp(player.Point(5)+right*open+up*(open*.24f),grip+right*.58f+forward*.27f-up*.36f,peel),right-up*.53f);
                Impact=Mid("arm_L0_end_jnt","arm_R0_end_jnt");
                break;
            }
            case Fingers:
            {
                var flight=Flight(3,36);
                var loadKick=Hold(-8,1,3,11);
                var tuck=Hold(3,12,14,21);
                var kick=Sweep(t,14,22,.13f,.63f)*(1-Ease(24,34));
                var roll=Hold(22,35,38,55);
                var stumble=Hold(26,36,39,53);
                var jump=Flight(55,86);
                var brace=Hold(58,84,161,185);
                var load=Hold(42,54,55,63);
                var beat=Sweep(d,-10,0,.04f,.83f)*(1-Sweep(d,1,11,.46f,.94f))*brace;
                var coil=Hold(hits[nearest]-11,hits[nearest]-7,hits[nearest]-6,hits[nearest]-1)*brace;
                var chest=Vector3.Lerp(player.Head.position,player.Chest,.51f);
                var travel=Mathf.Clamp01((t-3)/33);
                var basePos=Stage(.06f*sway-.19f*roll,1.035f-.205f*loadKick+.74f*flight-.67f*travel+.67f*Ease(37,54)-.29f*load+.39f*jump,
                    1.96f-1.37f*travel+.22f*stumble-1.14f*Ease(45,78));
                var press=chest-forward*(.78f+.07f*coil)+right*(-.057f*side*beat+.033f*sway)+up*(.65f-.32f*beat+.06f*coil+.02f*breath+.29f*jump);
                var pos=Vector3.Lerp(basePos,press,brace);
                if (nearest==0) pos=Vector3.Lerp(pos,contact-forward*.91f-up*.096f,kick);
                var pitch=12+18*loadKick-80*Ease(3,22)-7*roll+98*Ease(34,50)-18*Ease(50,63)+19*load+brace*(34+31*beat-12*coil);
                var missed=EscapeTime<0 ? 0 : Ease(21,36);
                var sec=EscapeTime;
                var heave=Sweep(sec,.96f,1.38f)*(1-Sweep(sec,1.42f,1.85f));
                var turnOver=Sweep(sec,1.94f,2.67f);
                var tuckUnder=Sweep(sec,2.42f,3.04f);
                var stand=Sweep(sec,2.95f,3.95f,.08f,.97f);
                var catchBalance=Sweep(sec,3.79f,4.04f)*(1-Sweep(sec,4.04f,4.44f));
                var twist=missed*(1-stand)*Mathf.Sin(8.6f*sec);
                var low=.29f+.017f*twist+.10f*heave+.08f*turnOver+.14f*tuckUnder+.52f*stand-.055f*catchBalance;
                pos.y=Mathf.Lerp(pos.y,floor+low,missed);
                pos+=right*(.051f*twist+.225f*turnOver-.18f*stand)-forward*(.29f*tuckUnder+.11f*stand);
                pitch=Mathf.Lerp(pitch,-89+19*heave+79*turnOver+43*tuckUnder-29*stand+13*catchBalance,missed);
                roll*=1-missed;
                stumble*=1-missed;
                Root(pos,pitch,6*sway+3*side*beat+14*(turnOver-stand),-51*roll-9*jump-4*side*beat+8*twist+43*(turnOver-tuckUnder)-9*catchBalance);
                if (missed>0)
                {
                    Rotate("C1:Spine_ANIM",15*heave+22*(turnOver-stand),13*twist,8*(tuckUnder-stand));
                    Rotate("C1:Spine1_ANIM",8*twist+11*catchBalance,-9*twist,4*heave);
                    Rotate("C1:Head_ANIM",18*heave-12*twist-16*(turnOver-stand),12*twist,11*catchBalance);
                }
                Rotate("C1:Spine_ANIM",16*brace*beat-9*coil+28*stumble+21*tuck,0,3*breath);
                Rotate("C1:Spine1_ANIM",8*brace*Sweep(d,-5,2)*(1-Ease(hits[nearest]+2,hits[nearest]+9)),5*breath,0);
                Rotate("C1:Head_ANIM",8*Hold(hits[nearest]-3,hits[nearest]+3,hits[nearest]+4,hits[nearest]+11)*brace,3*breath,3*sway);
                var face=P("C1:Head_ANIM");
                var pad=face-up*.185f;
                _body.position+=Vector3.ClampMagnitude(contact-pad,.46f)*beat*beat;
                var left=Stage(-.29f,.107f,.82f-.35f*Ease(24,42)-1.49f*Ease(60,86));
                var rightFoot=Stage(.29f,.107f,1.42f-.59f*Ease(23,40)-1.43f*Ease(61,84));
                left+=up*(.32f*flight+.38f*jump);
                rightFoot+=up*(.24f*flight+.46f*jump);
                left=Vector3.Lerp(left,pos+forward*.46f-right*.22f-up*.34f,tuck);
                rightFoot=Vector3.Lerp(rightFoot,pos+forward*.31f+right*.18f-up*.44f,Hold(5,13,15,22));
                left=Vector3.Lerp(left,pos+forward*.74f-right*.26f-up*.18f,missed);
                rightFoot=Vector3.Lerp(rightFoot,pos+forward*.86f+right*.21f-up*.18f,missed);
                if (missed>0)
                {
                    var ankle=pos+up*(floor+.096f-pos.y);
                    var plantLeft=Sweep(sec,.79f,1.25f);
                    var plantRight=Sweep(sec,1.62f,2.39f);
                    left=Vector3.Lerp(left,ankle-right*.28f+forward*(.45f-.26f*stand)+up*(.095f*Mathf.Sin(tuckUnder*Mathf.PI)),plantLeft);
                    rightFoot=Vector3.Lerp(rightFoot,ankle+right*.27f+forward*(.61f-.77f*tuckUnder)+up*(.16f*Mathf.Sin(turnOver*Mathf.PI)),plantRight);
                }
                var extension=contact+up*.016f;
                var plant=Hold(62,82,162,184);
                left+=right*(-.12f*plant)+forward*(.19f*plant);
                rightFoot+=right*(.12f*plant)-forward*(.13f*plant);
                Limb("C1:LeftUpLeg_ANIM","C1:LeftLeg_ANIM","C1:LeftFoot_ANIM",Vector3.Lerp(left,extension-right*.14f,kick),forward*.93f-right*.32f+up*(.05f+.92f*kick));
                Limb("C1:RightUpLeg_ANIM","C1:RightLeg_ANIM","C1:RightFoot_ANIM",Vector3.Lerp(rightFoot,extension+right*.14f,kick),forward*.93f+right*.35f+up*(.05f+.92f*kick));
                Impact=nearest==0 ? Mid("C1:LeftFoot_ANIM","C1:RightFoot_ANIM") : P("C1:Head_ANIM")-up*.185f;
                break;
            }
            case Armsy:
            {
                var recoil=Mathf.SmoothStep(0,1,(EscapeTime-.13f)/.55f);
                var stagger=Mathf.Sin(recoil*Mathf.PI);
                var cut=Hold(2,21,22,41);
                var plant=Ease(21,44);
                var pin=Hold(23,43,120,137);
                var back=Ease(121,145);
                float Drop(float beat) => Sweep(t,beat-9,beat,.04f,.46f)*(1-Ease(beat+2,beat+13));
                float Draw(float beat) => Hold(beat-24,beat-10,beat-8,beat+1);
                var left=Drop(67);
                var rightHit=Drop(86);
                var both=Drop(118);
                var compression=left+rightHit+both;
                var wind=Draw(118);
                var torque=.52f*Struggle+Draw(67)-left-Draw(86)+rightHit;
                var lean=19+21*plant+14*cut+9*compression-13*wind-23*back;
                var pos=Stage(.22f*cut+.09f*torque+.023f*sway,1.02f-.34f*plant-.22f*cut-.13f*compression+.12f*wind+.27f*back,
                    1.42f-1.27f*Ease(-5,21)-.88f*plant+.33f*back);
                pos.y+=.105f*Struggle+.34f*recoil+.09f*stagger;
                lean=Mathf.Lerp(lean,5,recoil)-19*stagger;
                Root(pos,lean,41*cut-15*torque,8*torque-11*cut);
                Rotate("Spine_C0_0_jnt",11*plant+5*breath+9*compression,13*torque,-9*torque);
                Rotate("Spine_C0_2_jnt",12*cut-7*wind+6*compression,-14*cut,4*sway);
                Rotate("Neck_C0_head_jnt",13-14*wind+11*compression,7*sway,-6*torque);
                var ribs=player.Chest+up*.09f;
                var knees=Mid("Arm_R0_0_jnt","Arm_L0_0_jnt");
                var anchor=Vector3.Lerp((player.Point(9)+player.Point(15))*.5f,ribs,plant);
                _body.position+=Vector3.ClampMagnitude(anchor+up*(.39f-.09f*compression+.09f*wind)-forward*.22f-knees,.96f)*Hold(6,20,120,140)*(1-recoil);
                Vector3 Hammer(float sign,float beat)
                {
                    var rest=ribs+right*(sign*.48f)-forward*.24f+up*(.29f+.046f*sway);
                    var striking=ribs-right*(sign*.095f);
                    var high=ribs+up*(.88f+.12f*wind)+right*(sign*.31f)-forward*.37f;
                    var hand=Vector3.Lerp(rest,high,Draw(beat)+wind);
                    hand=Vector3.Lerp(hand,striking,Drop(beat));
                    hand=Vector3.Lerp(hand,ribs+right*(sign*.044f),both);
                    var sweep=anchor+right*(sign*.62f*(1-2*Ease(12,30)))+up*.025f;
                    return Vector3.Lerp(hand,sweep,cut);
                }
                Limb("Arm_L0_0_jnt","Arm_L0_3_jnt","Arm_L0_end_jnt",Hammer(-1,67),-right-forward*.5f);
                Limb("Arm_R0_0_jnt","Arm_R0_3_jnt","Arm_R0_end_jnt",Hammer(1,86),right-forward*.5f);
                var knuckle=nearest==1 ? P("Arm_L0_end_jnt") : nearest==2 ? P("Arm_R0_end_jnt") : Mid("Arm_L0_end_jnt","Arm_R0_end_jnt");
                _body.position+=Vector3.ClampMagnitude(contact-knuckle,.24f)*Hold(hits[nearest]-8,hits[nearest],hits[nearest]+1,hits[nearest]+10);
                Limb("arm_L1_0_jnt","arm_L1_2_jnt","arm_L1_end_jnt",Vector3.Lerp(ribs-right*.6f+up*.2f,player.Point(13),pin),-right-up*.36f);
                Limb("arm_R1_0_jnt","arm_R1_3_jnt","arm_R1_end_jnt",Vector3.Lerp(ribs+right*.6f+up*.2f,player.Point(7),pin),right-up*.36f);
                Limb("Arm_R1_0_jnt","Arm_R1_3_jnt","Arm_R1_end_jnt",player.Point(0)+right*.31f+up*(.22f+.09f*breath),right-forward);
                Limb("Leg_L0_thigh_jnt","Leg_L0_calf_jnt","Leg_L0_foot_jnt",Stage(-.46f,.16f+.31f*Flight(15,36),.51f-1.54f*Ease(15,36)),forward-right*.63f);
                Limb("Leg_R0_thigh_jnt","Leg_R0_calf_jnt","Leg_R0_foot_jnt",Stage(.49f,.16f+.29f*Flight(25,46),.23f-1.11f*Ease(25,46)),forward+right*.61f);
                Limb("leg_L1_thigh_jnt","leg_L1_calf_jnt","leg_L1_foot_jnt",Stage(-.57f,.17f+.18f*Flight(26,44),.83f-1.14f*Ease(26,44)),forward-right*.47f);
                Limb("Leg_R1_thigh_jnt","Leg_R1_calf_jnt","Leg_R1_foot_jnt",Stage(.54f,.17f+.19f*Flight(32,53),.7f-1.09f*Ease(32,53)),forward+right*.48f);
                if (recoil>0) _body.position+=-forward*(3.03f*recoil)+right*(.14f*stagger);
                Impact=nearest==1 ? P("Arm_L0_end_jnt") : nearest==2 ? P("Arm_R0_end_jnt") : Mid("Arm_L0_end_jnt","Arm_R0_end_jnt");
                break;
            }
            case CreepyVirginia:
            {
                var dash=Ease(-12,24);
                var circle=Sweep(t,46,90,.05f,.91f);
                var spin=Quaternion.AngleAxis(164*circle,up);
                var flank=spin*right;
                var ahead=spin*forward;
                var grip=Hold(4,24,90,98);
                var lean=Hold(12,27,41,65);
                var wind=Hold(88,100,103,112);
                var vault=Flight(102,126);
                var land=Hold(121,127,129,139);
                var cross=Ease(102,126);
                var pull=Flight(46,90);
                var step=Stage(.82f*(1-dash),0,2.14f*(1-dash));
                var center=step-ahead*(.53f-.18f*pull-.29f*wind-1.55f*cross)+flank*(.05f*sway+.29f*pull);
                var pos=center+up*(.81f-.29f*lean+.13f*pull-.39f*wind+1.1f*vault-.29f*land);
                Root(pos,14+22*lean-19*pull+28*wind-25*vault+21*land,164*circle-26*(1-dash)+18*pull,-24*pull+7*breath);
                Rotate("Spine_C0_0_jnt",16*lean-20*vault+16*land,-22*pull,8*sway);
                Rotate("Spine_C0_2_jnt",12*wind-14*pull,9*breath,-12*pull);
                Rotate("Neck_C0_head_jnt",8*lean+11*land,-19*pull,-9*sway);
                Rotate("Arm_L0_0_jnt",26*vault-21*lean,14*pull,25*pull+11*breath);
                Rotate("Arm_R0_0_jnt",19*vault-18*lean,-13*pull,-26*pull-7*sway);
                Rotate("Arm_L1_0_jnt",-25*vault+14*wind,7*breath,21*land);
                Rotate("Arm_R1_0_jnt",-17*vault+26*wind,-8*sway,-19*land);
                Vector3 Foot(float sign,float z,float delay)
                {
                    var cycle=Flight(42+delay,59+delay)+Flight(64+delay,82+delay);
                    return center+flank*sign*(.57f+.22f*land)+ahead*z+up*(.11f+.25f*cycle+.92f*vault);
                }
                Limb("Leg_L1_0_jnt","Leg_L1_3_jnt","Leg_L1_end_jnt",Foot(-1,.14f,1),-flank+ahead*.67f);
                Limb("Leg_R1_0_jnt","Leg_R1_3_jnt","Leg_R1_end_jnt",Foot(1,.14f,9),flank+ahead*.61f);
                Limb("Leg_L2_0_jnt","Leg_L2_3_jnt","Leg_L2_end_jnt",Foot(-1,-.55f,11),-flank-ahead*.6f);
                Limb("Leg_R2_0_jnt","Leg_R2_3_jnt","Leg_R2_end_jnt",Foot(1,-.55f,2),flank-ahead*.55f);
                Vector3 Hook(float sign)
                {
                    var foot=Foot(sign,.53f,4);
                    var ankle=player.Point(sign<0 ? 16 : 10);
                    var heel=Vector3.Lerp(ankle,player.Point(0),Ease(82,90));
                    var clamp=Vector3.Lerp(foot,heel+up*(.06f*Ease(82,90)),grip);
                    return Vector3.Lerp(clamp,player.Chest+flank*(sign*.09f)+up*.11f,Hold(115,126,136,153));
                }
                Limb("Leg_L0_0_jnt","Leg_L0_3_jnt","Leg_L0_end_jnt",Hook(-1),-flank+ahead);
                Limb("Leg_R0_0_jnt","Leg_R0_3_jnt","Leg_R0_end_jnt",Hook(1),flank+ahead);
                Impact=Mid("Leg_L0_end_jnt","Leg_R0_end_jnt");
                break;
            }
            case Legsy:
            {
                var twist=.40f*Struggle+Hold(-9,9,13,22)-Hold(15,27,33,49);
                var release=Sweep(EscapeTime,.16f,.46f);
                var recoil=Sweep(EscapeTime,.21f,.74f);
                var hook=Hold(39,55,118,131)*(1-release);
                var load=Hold(50,66,67,85);
                var flip=LegsyTurn(t);
                var reach=Mathf.Sin(flip*3.14159265f);
                var impact=Hold(111,117,120,135);
                var recovery=Ease(120,142);
                var crawl=Ease(22,51);
                var set=Ease(46,66);
                var pos=Stage(.19f*twist+.03f*sway-.1f*set,.47f+.027f*breath-.109f*load+.2f*reach-.122f*impact,1.08f-.68f*crawl+.64f*set+.16f*flip);
                pos-=forward*(.53f*recoil+.105f*Struggle);
                pos.y+=.063f*Struggle;
                pos+=up*(.12f*Mathf.Sin(Mathf.PI*recoil));
                Root(pos,13+15*crawl+10*load-62*flip+24*recovery-26*release+17*recoil,25*twist+22*recoil,-8*twist+5*sway-11*release);
                Rotate("spine_C0_1_jnt",8*load-12*flip-14*impact+9*recovery,-21*twist,5*breath);
                Rotate("spine_C0_3_jnt",-14*Hold(93,118,120,139),-13*twist,5*sway);
                var shin=Vector3.Lerp(player.Point(9),player.Point(10),.55f);
                var sweep=Hold(-4,19,27,46);
                var arc=Sweep(t,13,31,.08f,.92f);
                var scythe=shin+right*(.77f-1.54f*arc)+up*(.24f*(1-sweep));
                var ankles=Mid("leg_L0_0_jnt","leg_R0_0_jnt");
                var offset=legs-ankles;
                _body.position+=Vector3.ClampMagnitude(offset-offset.normalized*1.31f,.39f)*hook*Ease(61,79)*Mathf.Clamp01((offset.magnitude-1.31f)*12);
                var post=Stage(-.1f*set,.068f,1.08f-.68f*crawl+.64f*set);
                Limb("arm_L0_0_jnt","arm_L0_1_jnt","arm_L0_end_jnt",post-right*.41f+forward*.21f,-right-forward);
                Limb("arm_R0_0_jnt","arm_R0_1_jnt","arm_R0_end_jnt",post+right*.4f+forward*.13f,right-forward);
                Limb("arm_L2_0_jnt","arm_L2_1_jnt","arm_L2_end_jnt",post-right*.44f-forward*.45f+up*(.11f*Flight(52,66)),-right-forward);
                Limb("arm_R2_0_jnt","arm_R2_1_jnt","arm_R2_end_jnt",post+right*.4f-forward*.39f+up*(.15f*Flight(47,63)),right-forward);
                Rotate("arm_R1_0_jnt",14*load-17*reach+21*impact,16*twist,7*sway);
                var guard=Center+up*(.56f-.51f*Hold(29,44,51,63))+forward*(.93f-1.85f*flip);
                var left=Vector3.Lerp(guard-right*(.67f+.16f*release),player.Point(16)-right*.038f-up*.025f,Hold(43,60,118,134)*(1-release));
                var foot=Vector3.Lerp(guard+right*.64f,scythe,sweep);
                foot=Vector3.Lerp(foot,player.Point(10)+right*.038f-up*.025f,hook);
                var bend=forward*(.85f-1.7f*flip)+up*(.46f-.83f*reach);
                Limb("leg_L0_0_jnt","leg_L0_3_jnt","leg_L0_end_jnt",left,-right*.86f+bend);
                Limb("leg_R0_0_jnt","leg_R0_3_jnt","leg_R0_end_jnt",foot,right*.86f+bend);
                Impact=nearest==0 ? P("leg_R0_end_jnt") : Mid("leg_L0_end_jnt","leg_R0_end_jnt");
                break;
            }
        }
        if (control<1)
        {
            var goal=Center;
            foreach (var (bone,rotation) in _incoming)
                bone.localRotation=Quaternion.Slerp(rotation,bone.localRotation,control);
            _body.rotation=Quaternion.Slerp(_rest,_body.rotation,control);
            _body.position+=Vector3.Lerp(from,goal,control)-Center;
        }
    }

    internal void Pose(float frame,int[] hits,int nearest,ExecutionRig player,Vector3 contact)
    {
        foreach (var (joint,rotation) in _adjusted) joint.localRotation=rotation;
        _adjusted.Clear();
        float Ease(float a,float b) => Mathf.SmoothStep(0,1,(frame-a)/(b-a));
        float Span(float a,float b,float c,float d) => Ease(a,b)*(1-Ease(c,d));
        Vector3 P(string name) => _bones[name].position;
        Vector3 Mid(string a,string b) => (P(a)+P(b))*.5f;
        var now=Seconds(frame);
        var dt=now-_lastTime;
        _lastTime=now;
        if (float.IsFinite(dt))
        {
            _frames++;
            var duration=Time.deltaTime;
            _longestFrame=Mathf.Max(_longestFrame,duration);
            if (duration>.05f) _slowFrames++;
        }
        if (_type!=Twins)
        {
            Direct(frame,hits,nearest,player,contact,dt);
            _lastFrame=frame;
            return;
        }
        Animate(frame);
        var legs=(player.Point(10)+player.Point(16))*.5f;
        var distance=4.2f-2.98f*Ease(-65,17)+.57f*Ease(18,45)-1.17f*Ease(83,177)+1.31f*Ease(184,216)-1.53f*Ease(216,240);
        var yaw=10*Struggle-14*Span(-12,9,44,58)+19*Span(170,191,208,241);
        var lateral=.12f*Struggle+.39f*Span(-15,8,42,60)-.46f*Span(81,152,194,228);
        _body.rotation=Quaternion.AngleAxis(yaw,Vector3.up)*_rest;
        var at=_origin-_forward*distance+_right*lateral;
        if (Physics.Raycast(at+Vector3.up*1.6f,Vector3.down,out var ground,3.4f,Construction.Utils.Layers.GroundMask,QueryTriggerInteraction.Ignore) && ground.normal.y>.55f)
            at.y=ground.point.y;
        var floor=at.y;
        void Lower(string start,string head)
        {
            var joint=_bones[start];
            var line=P(head)-joint.position;
            var flat=Vector3.ProjectOnPlane(line,Vector3.up);
            if (flat.sqrMagnitude<.0025f) return;
            var target=flat.normalized*line.magnitude+Vector3.up*Mathf.Clamp(line.y,-.22f,.16f);
            Turn(joint,Quaternion.FromToRotation(line,target));
        }
        Lower("C1:C_spineA0_SC","C1:C_headA0_SC");
        Lower("C1:C_spineB0_SC","C1:C_headB0_SC");
        var low=float.PositiveInfinity;
        foreach (var foot in _feet) low=Mathf.Min(low,foot.position.y);
        at.y+=Center.y-low+.075f;
        at.y=Mathf.Clamp(at.y,floor+.37f,floor+.61f);
        if (dt>=0 && dt<.2f)
            at.y=Mathf.MoveTowards(_baseY,at.y,2.8f*dt);
        _baseY=at.y;
        _body.position+=at-Center;
        void Place(Vector3 from,Vector3 target,float weight,float down,float up)
        {
            var delta=target-from;
            delta.y=Mathf.Clamp(delta.y,-down,up);
            _body.position+=delta*weight;
        }
        void Pair(string a,string b,string c,string d,Vector3 left,Vector3 right,float weight)
        {
            Reach(a,b,left,weight);
            Reach(c,d,right,weight);
            Impact=Mid(b,d);
        }
        Impact=Center;
        var grab=Span(-5,16,45,64)+Span(151,182,215,231);
        var baseA=Mid("C1:L_armA0_SC","C1:R_armA0_SC");
        Place(baseA,legs-_forward*.29f+Vector3.up*.31f,grab,.21f,.06f);
        var rolled=frame>80;
        Pair("C1:L_armA0_SC","C1:L_handA00_SC","C1:R_armA0_SC","C1:R_handA00_SC",player.Point(rolled ? 10 : 16),player.Point(rolled ? 16 : 10),grab);
        if (nearest==3)
        {
            var pounce=Span(215,239,247,273);
            Place(P("C1:R_armB0_SC"),contact-_forward*.23f+Vector3.up*.24f,pounce,.16f,.04f);
            Reach("C1:R_armB0_SC","C1:R_handB00_SC",contact,pounce);
            Impact=P("C1:R_handB00_SC");
        }
        void Plant(string baseBone,string end)
        {
            var groundPoint=P(end);
            if (groundPoint.y>=floor+.065f) return;
            groundPoint.y=floor+.065f;
            Reach(baseBone,end,groundPoint,1);
        }
        Plant("C1:L_leg0_SC","C1:L_foot00_SC");
        Plant("C1:R_leg0_SC","C1:R_foot00_SC");
        Plant("C1:L_armB0_SC","C1:L_handB00_SC");
        Plant("C1:R_armB0_SC","C1:R_handB00_SC");
    }
}
