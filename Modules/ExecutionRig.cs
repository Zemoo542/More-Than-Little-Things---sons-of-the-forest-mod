using System;
using System.Collections.Generic;
using RedLoader;
using Sons.Ai.Vail;
using SonsSdk;
using UnityEngine;
using TheForest.Utils;
using Object = UnityEngine.Object;

namespace MoreThanLittleThings.Modules;

internal sealed class ExecutionRig
{
    private static readonly string[] Names = {
        "Hips", "Spine", "Spine2", "Neck", "Head",
        "LeftArm", "LeftForeArm", "LeftHand", "LeftUpLeg", "LeftLeg", "LeftFoot",
        "RightArm", "RightForeArm", "RightHand", "RightUpLeg", "RightLeg", "RightFoot"
    };
    private static readonly string[] Cannibal = {
        "c_hip_SC", "C_spine0_SC", "C_spine2_SC", "C_neck0_SC", "C_head0_SC",
        "L_arm0_SC", "L_arm1_SC", "L_hand00_SC", "L_leg0_SC", "L_leg1_SC", "L_foot00_SC",
        "R_arm0_SC", "R_arm1_SC", "R_hand00_SC", "R_leg0_SC", "R_leg1_SC", "R_foot00_SC"
    };
    private static readonly HumanBodyBones[] Human = {
        HumanBodyBones.Hips, HumanBodyBones.Spine, HumanBodyBones.Chest, HumanBodyBones.Neck, HumanBodyBones.Head,
        HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand,
        HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot,
        HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand,
        HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot
    };
    private readonly Transform[] _bones;
    private readonly Quaternion[] _rotations = new Quaternion[17];
    private Vector3 _hip;
    private bool _saved;
    internal Vector3 Point(int n) => _bones[n].position;
    internal Transform Head => _bones[4];
    internal Vector3 Floor
    {
        get
        {
            var ground = (_bones[10].position + _bones[16].position) * .5f;
            ground.y = Mathf.Min(_bones[10].position.y, _bones[16].position.y) - .09f;
            return ground;
        }
    }
    internal bool Alive => _bones[0] != null && Head != null;

    private ExecutionRig(Transform[] bones)
    {
        _bones = bones;
        for (var n = 0; n < 2; n++)
        {
            var hand = bones[7 + 6*n];
            var axis = hand.position - bones[6 + 6*n].position;
            foreach (var finger in hand.GetComponentsInChildren<Transform>(true))
            {
                if (finger.parent == hand && finger.name.Contains("Middle", StringComparison.OrdinalIgnoreCase))
                {
                    axis = finger.position - hand.position;
                    break;
                }
            }
            _handAxis[n] = Quaternion.Inverse(hand.rotation) * axis.normalized;
        }
    }

    internal static ExecutionRig? Bind(Transform root)
    {
        var animator = root.GetComponent<Animator>();
        var bones = new Transform[Names.Length];
        if (animator != null && animator.isInitialized && animator.isHuman)
        {
            for (var i = 0; i < Human.Length; i++)
            {
                bones[i] = animator.GetBoneTransform(Human[i]);
            }
            if (Array.Exists(bones,x=>x==null)) return null;
            var rig=new ExecutionRig(bones);
            rig._middleKnuckle[0]=animator.GetBoneTransform(HumanBodyBones.LeftMiddleProximal);
            rig._middleKnuckle[1]=animator.GetBoneTransform(HumanBodyBones.RightMiddleProximal);
            rig._indexKnuckle[0]=animator.GetBoneTransform(HumanBodyBones.LeftIndexProximal);
            rig._indexKnuckle[1]=animator.GetBoneTransform(HumanBodyBones.RightIndexProximal);
            return rig;
        }
        else
        {
            var joints = new Dictionary<string, Transform>(StringComparer.OrdinalIgnoreCase);
            foreach (var child in root.GetComponentsInChildren<Transform>(true))
            {
                var name = child.name;
                name = name[(name.LastIndexOf(':') + 1)..];
                if (name.EndsWith("_ANIM", StringComparison.Ordinal))
                {
                    name = name[..^5];
                }
                joints.TryAdd(name, child);
            }
            var layout = joints.ContainsKey(Cannibal[0]) ? Cannibal : Names;
            for (var i = 0; i < layout.Length; i++)
            {
                if (!joints.TryGetValue(layout[i], out var joint))
                {
                    RLog.Warning($"[MoreThanLittleThings] {root.name} missing {layout[i]} from {joints.Count} joints.");
                    return null;
                }
                bones[i] = joint;
            }
        }

        return Array.Exists(bones, b => b == null) ? null : new ExecutionRig(bones);
    }

    internal static bool CopyBody(VailActorTypeId type, Transform stage, out Transform? demonRoot, ExecutionRig? player = null, Transform? live = null)
    {
        demonRoot = null;
        var actor = player == null ? live ?? ActorTools.GetPrefab(type)?.transform : TheForest.Utils.LocalPlayer.Animator.transform;
        if (actor == null)
        {
            return false;
        }
        var root = actor;
        stage.localScale = root.localScale;
        var map = new Dictionary<int, Transform> { [root.GetInstanceID()] = stage };
        Transform Copy(Transform child)
        {
            if (child == null)
            {
                return stage;
            }

            var id = child.GetInstanceID();
            if (map.TryGetValue(id, out var existing))
            {
                return existing;
            }

            var clone = new GameObject(child.name).transform;
            clone.SetParent(Copy(child.parent), false);
            clone.localPosition = child.localPosition;
            clone.localRotation = child.localRotation;
            clone.localScale = child.localScale;
            map.Add(id, clone);
            return clone;
        }

        if (player == null && type is (VailActorTypeId.Demon or VailActorTypeId.DemonBoss))
        {
            var model = type == VailActorTypeId.DemonBoss ? "MutantDemonBoss" : "MutantDemon";
            var rig = root.Find($"VisualRoot/{model}RenderRig");
            if (rig == null)
            {
                return false;
            }
            var skeleton = rig.Find("root_C0_0_jnt");
            if (skeleton == null)
            {
                return false;
            }
            demonRoot = Copy(skeleton);
            foreach (var bone in skeleton.GetComponentsInChildren<Transform>(true))
            {
                Copy(bone);
            }
        }

        if (player==null && CreatureExecution.PathFor(type) is { } path)
        {
            var rig=root.Find(path);
            if (rig==null) throw new InvalidOperationException($"Missing {type} rig {path}.");
            foreach (var node in rig.GetComponentsInChildren<Transform>(true)) Copy(node);
        }
        var lowDetail = new HashSet<int>();
        foreach (var group in actor.GetComponentsInChildren<LODGroup>(true))
        {
            var levels = group.GetLODs();
            for (var i = 1; i < levels.Length; i++)
            {
                foreach (var renderer in levels[i].renderers)
                {
                    if (renderer != null)
                    {
                        lowDetail.Add(renderer.GetInstanceID());
                    }
                }
            }
            if (levels.Length > 0)
            {
                foreach (var renderer in levels[0].renderers)
                {
                    if (renderer != null)
                    {
                        lowDetail.Remove(renderer.GetInstanceID());
                    }
                }
            }
        }

        void Surface(Renderer source,Renderer target)
        {
            var materials=source.sharedMaterials;
            target.sharedMaterials=materials;
            if (live==null) return;
            var block=new MaterialPropertyBlock();
            source.GetPropertyBlock(block);
            if (!block.isEmpty) target.SetPropertyBlock(block);
            for (var slot=0;slot<materials.Length;slot++)
            {
                source.GetPropertyBlock(block,slot);
                if (!block.isEmpty) target.SetPropertyBlock(block,slot);
            }
        }
        if (live!=null || player==null && type==VailActorTypeId.Elise)
        {
            foreach (var part in root.GetComponentsInChildren<MeshFilter>(true))
            {
                var claw=type==VailActorTypeId.Elise && part.name is "L_EliseWeapon" or "R_EliseWeapon";
                if (!claw && live==null) continue;
                var mesh=part.GetComponent<MeshRenderer>();
                if (mesh==null || part.sharedMesh==null || lowDetail.Contains(mesh.GetInstanceID())) continue;
                if (live!=null && (!mesh.enabled || mesh.forceRenderingOff || !mesh.gameObject.activeInHierarchy)) continue;
                if (!claw)
                {
                    var bone=part.transform;
                    while (bone!=null && bone!=root && bone.name!=Cannibal[0] && bone.name!=Cannibal[7] && bone.name!=Cannibal[13])
                        bone=bone.parent;
                    if (bone==null || bone==root || bone.name!=Cannibal[0]) continue;
                }
                var item=Copy(part.transform).gameObject;
                item.AddComponent<MeshFilter>().sharedMesh=part.sharedMesh;
                Surface(mesh,item.AddComponent<MeshRenderer>());
            }
        }
        var skins = new Dictionary<int, SkinnedMeshRenderer>();
        var equipped = new HashSet<int>();
        void Collect(Transform source, bool worn)
        {
            if (source == null)
            {
                return;
            }
            foreach (var skin in source.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var id = skin.GetInstanceID();
                skins[id] = skin;
                if (worn)
                {
                    equipped.Add(id);
                }
            }
        }
        Collect(actor, false);
        if (player != null)
        {
            var race = LocalPlayer.RaceSystem;
            if (race != null)
            {
                var head = race.GetHead();
                var arms = race._arms;
                if (head != null) Collect(head.transform, true);
                if (arms != null) Collect(arms.transform, true);
            }
            var clothing = LocalPlayer.ClothingSystem;
            if (clothing != null)
            {
                foreach (var piece in clothing._clothingHookupData)
                {
                    if (piece != null && piece.Instance != null)
                    {
                        Collect(piece.Instance, true);
                    }
                }
            }
        }
        if (player != null)
        {
            for (var i = 0; i < player._bones.Length; i++)
            {
                player._bones[i] = Copy(player._bones[i]);
            }
        }
        var count = 0;
        foreach (var (id, skin) in skins)
        {
            if (skin.sharedMesh == null || lowDetail.Contains(id))
            {
                continue;
            }
            if (player == null && ((live == null ? !skin.gameObject.activeSelf : !skin.gameObject.activeInHierarchy || !skin.enabled || skin.forceRenderingOff) || skin.rootBone == null || !skin.rootBone.IsChildOf(root)))
            {
                continue;
            }
            if (player != null && !equipped.Contains(id) && !skin.gameObject.activeInHierarchy)
            {
                continue;
            }
            var original = skin.bones;
            if (original.Length == 0)
            {
                continue;
            }
            if (player != null)
            {
                var bound = false;
                foreach (var bone in original)
                {
                    if (bone != null && bone.IsChildOf(root))
                    {
                        bound = true;
                        break;
                    }
                }
                if (!bound)
                {
                    continue;
                }
            }
            var bones = new Transform[original.Length];
            for (var j = 0; j < bones.Length; j++)
            {
                bones[j] = Copy(original[j]);
            }

            var container = skin.transform.IsChildOf(root) ? Copy(skin.transform) : new GameObject(skin.name).transform;
            if (container.parent == null && container != stage)
            {
                container.SetParent(stage, false);
                container.localPosition = root.InverseTransformPoint(skin.transform.position);
                container.localRotation = Quaternion.Inverse(root.rotation) * skin.transform.rotation;
                container.localScale = skin.transform.lossyScale / root.lossyScale.x;
            }
            var body = container.gameObject.AddComponent<SkinnedMeshRenderer>();
            body.sharedMesh = skin.sharedMesh;
            Surface(skin,body);
            body.bones = bones;
            body.rootBone = skin.rootBone != null && skin.rootBone.IsChildOf(root) ? Copy(skin.rootBone) : stage;
            if (player != null || live != null)
            {
                for (var blend = 0; blend < skin.sharedMesh.blendShapeCount; blend++)
                {
                    body.SetBlendShapeWeight(blend, skin.GetBlendShapeWeight(blend));
                }
                if (player != null) RLog.Msg($"[MoreThanLittleThings] Rescue stand-in: {skin.name} ({original.Length} bones).");
            }
            body.updateWhenOffscreen = true;
            count++;
        }

        RLog.Msg($"[MoreThanLittleThings] {type} preview mapped {count} of {skins.Count} skins.");
        return player == null ? count > 0 : count > 1;
    }

    private readonly List<(Transform Joint, Quaternion Neutral, float Angle, bool Left)> _digits = new();

    private readonly List<(Transform Bone, Quaternion Neutral, float Degrees)> _face = new();
    private readonly List<(SkinnedMeshRenderer Skin, int Index, float Weight)> _blends = new();
    private readonly Vector3[] _poles = new Vector3[4];
    private readonly Vector3[] _reachDirections = new Vector3[4];
    private readonly Quaternion[] _lastArm = new Quaternion[17];
    private readonly Vector3[] _handAxis = new Vector3[2];
    internal bool CloseCombat;
    internal bool PlantFeet;
    internal Vector3 VictimHead;
    internal Vector3 VictimChest;
    internal Vector3 VictimHip;

    internal void ResetPose()
    {
        Array.Clear(_poles);
        Array.Clear(_reachDirections);
        _grounded = false;
        Release=0;
    }
    internal Vector3 Away;
    internal float LeftHold;
    internal float RightHold;
    internal Vector3 Shaft;
    internal int Primary = 13;
    internal Transform Wrist(int joint) => _bones[joint];

    private readonly List<(Transform Joint, Transform Tip, int Side, float Angle)> _gripJoints = new();
    private readonly List<(Transform Joint, Quaternion Rotation)> _fingerRest = new();

    private readonly Transform?[] _middleKnuckle=new Transform?[2];
    private readonly Transform?[] _indexKnuckle=new Transform?[2];

    private void BindGrip()
    {
        if (_gripJoints.Count==0)
        {
            foreach (var side in new[] {-1,1})
            {
                var hand = _bones[side<0 ? 7 : 13];
                var joints = new Dictionary<string,Transform>();
                foreach (var bone in hand.GetComponentsInChildren<Transform>(true))
                {
                    var name = bone.name;
                    if (name.EndsWith("_ANIM",StringComparison.Ordinal)) name=name[..^5];
                    joints[name[(name.LastIndexOf(':')+1)..]] = bone;
                }
                var slot=side<0 ? 0 : 1;
                var prefixHand=side<0 ? "LeftHand" : "RightHand";
                if (_middleKnuckle[slot]==null) joints.TryGetValue(prefixHand+"Middle1",out _middleKnuckle[slot]);
                if (_indexKnuckle[slot]==null) joints.TryGetValue(prefixHand+"Index1",out _indexKnuckle[slot]);
                foreach (var finger in new[] {"Index","Middle","Ring","Pinky","Thumb"})
                {
                    var prefix = (side<0 ? "LeftHand" : "RightHand")+finger;
                    for (var i=1;i<=3;i++)
                    {
                        if (!joints.TryGetValue(prefix+i,out var joint) || !joints.TryGetValue(prefix+(i+1),out var tip)) continue;
                        var degrees = finger=="Thumb" ? i==1 ? 27f : i==2 ? 68f : 108f : i==1 ? 47f : i==2 ? 116f : 174f;
                        _gripJoints.Add((joint,tip,side,degrees*Mathf.Deg2Rad));
                    }
                }
            }
        }
    }

    internal void Fist(Quaternion facing,float weight)
    {
        if (weight<=0) return;
        BindGrip();
        var axis=(_bones[13].position-_bones[12].position).normalized;
        var inward=Vector3.ProjectOnPlane(facing*Vector3.left,axis).normalized;
        if (inward.sqrMagnitude<.01f) return;
        foreach (var (joint,tip,side,angle) in _gripJoints)
        {
            if (side<0) continue;
            _fingerRest.Add((joint,joint.localRotation));
            var direction=axis*Mathf.Cos(angle)+inward*Mathf.Sin(angle);
            if (joint.name.Contains("Thumb")) direction=-inward+Vector3.down*.35f;
            var turn=Quaternion.FromToRotation(tip.position-joint.position,direction);
            joint.rotation=Quaternion.Slerp(Quaternion.identity,turn,weight)*joint.rotation;
        }
    }

    internal float BraceKnee(int hand,Vector3[] pose,Vector3 center,Vector3 forward,Vector3 right,float strength)
    {
        BindGrip();
        var slot=hand==7 ? 0 : 1;
        var middle=_middleKnuckle[slot];
        var index=_indexKnuckle[slot];
        if (middle==null || index==null) return -1;
        var wrist=_bones[hand];
        var arm=hand-2;
        var side=hand==7 ? -1 : 1;
        var normal=(right*(side*.57f)-forward).normalized;
        var palm=center+normal*.096f-Vector3.up*.012f;
        var fingers=(Vector3.up-normal*.12f).normalized;
        var thumb=side*Vector3.Cross(fingers,normal);
        var knuckle=middle.position-wrist.position;
        var localPalm=Quaternion.Inverse(wrist.rotation)*knuckle*.74f;
        var frame=Quaternion.LookRotation(knuckle,index.position-middle.position);
        var grip=Quaternion.LookRotation(fingers,thumb)*Quaternion.Inverse(frame)*wrist.rotation;
        var rotation=Quaternion.Slerp(wrist.rotation,grip,strength);
        var end=palm-grip*localPalm;
        pose[hand]=Vector3.Lerp(wrist.position,end,strength);
        pose[hand-1]=Vector3.Lerp(Point(hand-1),(Point(arm)+end)*.5f+right*(side*.18f)-Vector3.up*.14f,strength);
        pose[hand==7 ? 18 : 20]=pose[hand]+fingers*.14f;
        Reach(arm,pose,1,right,braced:true);
        Aim(arm,arm+1,pose[hand-1]-Point(arm));
        Aim(arm+1,hand,pose[hand]-Point(arm+1));
        wrist.rotation=rotation;
        for (var j=arm;j<=hand;j++) _lastArm[j]=_bones[j].localRotation;
        foreach (var (joint,endJoint,fingerSide,angle) in _gripJoints)
        {
            if (fingerSide!=side) continue;
            _fingerRest.Add((joint,joint.localRotation));
            var curl=angle*.32f;
            var aim=joint.name.Contains("Thumb") ? thumb*.68f+fingers*.65f-normal*.15f : fingers*Mathf.Cos(curl)-normal*Mathf.Sin(curl);
            var turn=Quaternion.FromToRotation(endJoint.position-joint.position,aim);
            joint.rotation=Quaternion.Slerp(Quaternion.identity,turn,strength)*joint.rotation;
        }
        return (wrist.position+wrist.rotation*localPalm-palm).magnitude;
    }

    internal void HoldStick(Vector3 center,Quaternion facing,Vector3 shaft=default,float strength=1)
    {
        if (LeftHold<=0 && RightHold<=0) return;
        var forward = facing*Vector3.forward;
        var right = facing*Vector3.right;
        BindGrip();
        for (var hand=7;hand<=13;hand+=6)
        {
            var sign = hand==7 ? -1 : 1;
            var wrist = _bones[hand];
            var bracing=shaft.sqrMagnitude>.01f;
            var along=bracing ? shaft : Vector3.up;
            var inward=Vector3.ProjectOnPlane(-sign*right,along).normalized;
            var curl=bracing ? Vector3.Cross(along,inward)*sign : forward;
            var axis=Vector3.ProjectOnPlane(center-wrist.position,along);
            var grip = strength*(sign<0 ? LeftHold : RightHold)*Mathf.SmoothStep(1,0,(axis.magnitude-.13f)/.135f);
            var palm = bracing ? Quaternion.FromToRotation(wrist.rotation*_handAxis[sign<0 ? 0 : 1],curl)*wrist.rotation
                : Quaternion.LookRotation(Vector3.up*sign,forward*(-sign));
            wrist.rotation = Quaternion.Slerp(wrist.rotation,palm,grip);
            foreach (var (joint,tip,side,angle) in _gripJoints)
            {
                if (side!=sign) continue;
                _fingerRest.Add((joint,joint.localRotation));
                var direction = curl*Mathf.Cos(angle)+inward*Mathf.Sin(angle);
                var delta = Quaternion.FromToRotation(tip.position-joint.position,direction);
                joint.rotation = Quaternion.Slerp(Quaternion.identity,delta,grip)*joint.rotation;
            }
        }
    }

    internal void BindHands(Transform stage)
    {
        for (var hand = 7; hand <= 13; hand += 6)
        {
            foreach (var joint in _bones[hand].GetComponentsInChildren<Transform>(true))
            {
                var name = joint.name;
                var finger = name.Contains("handAFinger") && !name.Contains("Prnt");
                var thumb = name.Contains("handAThumb");
                if (!finger && !thumb)
                {
                    continue;
                }
                var angle = name.EndsWith("0_SC") ? 66f : name.EndsWith("1_SC") ? 82f : 58f;
                _digits.Add((joint, joint.localRotation, thumb ? angle * .48f : angle,hand==7));
            }
        }
        foreach (var bone in Head.GetComponentsInChildren<Transform>(true))
        {
            var angle = bone.name switch
            {
                var n when n.EndsWith("c_jaw_SC", StringComparison.OrdinalIgnoreCase) => 26f,
                var n when n.EndsWith("uprEyeLid_SC", StringComparison.OrdinalIgnoreCase) => 9f,
                var n when n.EndsWith("lwrEyeLid_SC", StringComparison.OrdinalIgnoreCase) => -5f,
                _ => 0f
            };
            if (angle != 0f)
            {
                _face.Add((bone,bone.localRotation,angle));
            }
        }
        foreach (var skin in stage.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            var mesh = skin.sharedMesh;
            for (var i = 0; i < mesh.blendShapeCount; i++)
            {
                var name = mesh.GetBlendShapeName(i);
                if (name.EndsWith("_angry",StringComparison.OrdinalIgnoreCase))
                {
                    _blends.Add((skin,i,96f));
                }
                else if (name.EndsWith("BlendTargetHeadOut",StringComparison.Ordinal))
                {
                    _blends.Add((skin,i,26f));
                }
            }
        }
        RLog.Msg($"[MoreThanLittleThings] Preview hand joints {_digits.Count}, face joints {_face.Count}, expressions {_blends.Count}.");
    }

    internal void Watch(Vector3 target, Vector3 forward, Vector3 angles, float anger, float open)
    {
        var delta = target - Head.position;
        var look = Quaternion.LookRotation(forward);
        if (delta.sqrMagnitude > .001f)
        {
            look = Quaternion.RotateTowards(look,Quaternion.LookRotation(delta),47f);
        }
        if (PlantFeet)
        {
            var turn=look*Quaternion.Inverse(Quaternion.LookRotation(forward));
            Head.rotation=Quaternion.RotateTowards(Quaternion.identity,turn,16f)*Head.rotation;
        }
        else Head.rotation=Quaternion.Slerp(Head.rotation,look,.72f)*Quaternion.Euler(angles.x,angles.y,angles.z);
        foreach (var (bone,rest,degrees) in _face)
        {
            bone.localRotation = rest * Quaternion.AngleAxis(degrees*(degrees > 20f ? open : anger), Vector3.right);
        }
        foreach (var (skin,index,weight) in _blends)
        {
            skin.SetBlendShapeWeight(index,anger*weight);
        }
    }

    internal void Grip(float left,float right)
    {
        foreach (var (joint, rest, angle, first) in _digits)
        {
            joint.localRotation = rest * Quaternion.AngleAxis(angle * (first ? left : right), Vector3.forward);
        }
    }

    internal float HeightOffset => ((_bones[8].position - _bones[9].position).magnitude +
        (_bones[9].position - _bones[10].position).magnitude - .92f) * .87f;

    internal Vector3 ImpactPoint(int joint, Vector3 facing)
    {
        if (joint is 10 or 16) return _bones[joint].position + facing*.055f;
        if (joint == 15)
        {
            return _bones[15].position + facing * .055f;
        }
        if (joint == 4)
        {
            return Head.position + facing * .082f;
        }
        Vector3 Knuckles(int index) => _bones[index].position + _bones[index].rotation * Vector3.left * .081f;
        return joint == 2 ? (Knuckles(7) + Knuckles(13)) * .5f : Knuckles(joint);
    }

    internal Transform Torso => _bones[2];
    internal Vector3 Chest => _bones[2].position;

    internal void BlendPose(float weight)
    {
        if (!_saved || weight>=1) return;
        _bones[0].localPosition=Vector3.Lerp(_hip,_bones[0].localPosition,weight);
        for (var i=0;i<_bones.Length;i++)
            _bones[i].localRotation=Quaternion.Slerp(_rotations[i],_bones[i].localRotation,weight);
    }

    internal void Restore()
    {
        if (!_saved)
        {
            return;
        }

        _saved = false;
        foreach (var (joint,rotation) in _fingerRest)
            if (joint!=null) joint.localRotation = rotation;
        _fingerRest.Clear();
        if (_bones[0] != null)
        {
            _bones[0].localPosition = _hip;
        }
        for (var i = 0; i < _bones.Length; i++)
        {
            if (_bones[i] != null)
            {
                _bones[i].localRotation = _rotations[i];
            }
        }
    }

    private void Aim(int a, int b, Vector3 direction)
    {
        var bone = _bones[a];
        var axis = _bones[b].position - bone.position;
        if (axis.sqrMagnitude > 0.000001f && direction.sqrMagnitude > 0.000001f)
        {
            bone.rotation = Quaternion.FromToRotation(axis, direction) * bone.rotation;
        }
    }

    private static Quaternion Frame(Vector3 up, Vector3 right)
    {
        return Quaternion.LookRotation(Vector3.Cross(right, up), up);
    }

    private void Orient(int a, int b, int l, int r, Vector3[] p)
    {
        var bone = _bones[a];
        var basis = Frame(_bones[b].position - bone.position, _bones[r].position - _bones[l].position);
        bone.rotation = Frame(p[b] - p[a], p[r] - p[l]) * Quaternion.Inverse(basis) * bone.rotation;
    }

    private readonly float[] _ground = new float[2];
    private readonly Vector3[] _normal = {Vector3.up,Vector3.up};
    private bool _grounded;
    internal Transform[]? Gait;
    internal float Stride;

    internal void Ground(Vector3[] track,float floor)
    {
        _grounded = true;
        for (var side=0;side<2;side++)
        {
            var index = 10+6*side;
            var foot = track[index];
            _ground[side] = floor;
            _normal[side] = Vector3.up;
            if (Physics.Raycast(new Vector3(foot.x,floor+1.2f,foot.z),Vector3.down,out var ground,2.5f,
                Construction.Utils.Layers.GroundMask,QueryTriggerInteraction.Ignore) && ground.normal.y>.55f)
            {
                _ground[side] = ground.point.y;
                _normal[side] = ground.normal;
            }
            var swing = Mathf.Max(0,foot.y-floor-.095f);
            foot.y = _ground[side]+.118f+swing;
            track[index] = foot;
        }
        var support = Mathf.Min(track[10].y-_ground[0],track[16].y-_ground[1]);
        var rise = ((_ground[0]+_ground[1])*.5f-floor)*Mathf.SmoothStep(1,0,(support-.14f)/.36f);
        for (var i=0;i<track.Length;i++)
            if (i is not (10 or 16)) track[i].y+=rise;
    }

    internal int RestVariant;
    internal float Release;

    private static Vector3 RestSegment(Vector3 start,Vector3 heading,float length,float floor,float padding)
    {
        var sample=start+heading*length;
        if (Physics.Raycast(new Vector3(sample.x,floor+.68f,sample.z),Vector3.down,out var hit,1.46f,
            Construction.Utils.Layers.GroundMask,QueryTriggerInteraction.Ignore) && hit.normal.y>.57f)
            floor=hit.point.y;
        var drop=Mathf.Clamp(floor+padding-start.y,-.88f*length,.88f*length);
        return heading*Mathf.Sqrt(Mathf.Max(0,length*length-drop*drop))+Vector3.up*drop;
    }

    private void Reach(int a, Vector3[] p, float extension, Vector3 right,bool braced=false)
    {
        var shoulder = _bones[a].position;
        var elbow = _bones[a + 1].position;
        var wrist = _bones[a + 2].position;
        var upper = (elbow - shoulder).magnitude;
        var lower = (wrist - elbow).magnitude;
        var foot = a is 8 or 14;
        var reach = p[a + 2] - shoulder;
        var index = (a - 5) / 3;
        var side = a < 11 ? -1f : 1f;
        var up = (p[3] - p[0]).normalized;
        var forward = Vector3.Cross(right, up).normalized;
        var outside = side * right;
        if (upper < .01f || lower < .01f) return;
        if (foot && PlantFeet)
        {
            var horizontal=Vector3.ClampMagnitude(Vector3.ProjectOnPlane(reach,Vector3.up),.44f);
            reach=horizontal+Vector3.up*Mathf.Min(reach.y,-.56f*(upper+lower));
        }
        if (!foot)
        {
            var local = p[a + 2] - p[a];
            var scale = Mathf.Min(1f,(upper+lower)/(CloseCombat ? .502f : .625f));
            reach = Vector3.Lerp(local * scale,reach,extension);
            var folded = Mathf.SmoothStep(1,0,reach.magnitude/.205f);
            reach += (forward*.16f + outside*.044f - up*.042f)*folded;
            var inward = Vector3.Dot(reach,outside);
            if (inward < -.04f)
            {
                var clearance = .143f - Vector3.Dot(reach,forward);
                reach += forward * Mathf.Max(0,clearance) * Mathf.Clamp01((-inward-.04f)*7f) * (1f-extension);
            }
        }
        if (reach.sqrMagnitude < .0001f) reach = (foot ? Vector3.down : forward)*.02f;
        var limit = foot ? upper+lower-.003f : (upper+lower)*Mathf.Lerp(.89f,.986f,extension);
        var minimum = Mathf.Max(Mathf.Abs(upper-lower)+.005f,foot ? 0f : (upper+lower)*(CloseCombat ? .31f : .21f));
        var restWeight=0f;
        var restBend=Vector3.zero;
        if (Release>0)
        {
            var variation=(RestVariant*7+index*3)%11;
            var stagger=variation*.015f;
            restWeight=Mathf.SmoothStep(0,1,(Release-stagger)/.83f);
            var feet=Vector3.ProjectOnPlane(_bones[0].position-_bones[3].position,Vector3.up).normalized;
            var outwards=Vector3.Cross(Vector3.up,feet)*Mathf.Sign(Vector3.Dot(outside,Vector3.Cross(Vector3.up,feet)));
            var floor=Mathf.Min(_ground[0],_ground[1]);
            var spread=foot ? .15f+.033f*variation : .51f+.091f*variation;
            var turn=foot ? spread-.17f-.033f*((variation+5)%8) : spread+.36f+.057f*((variation+3)%7);
            Vector3 Heading(float angle) => feet*Mathf.Cos(angle)+outwards*Mathf.Sin(angle);
            var high=RestSegment(shoulder,Heading(spread),upper,floor,foot ? .096f+.006f*variation : .069f);
            var low=RestSegment(shoulder+high,Heading(turn),lower,floor,foot ? .101f : .057f);
            restBend=high;
            reach=Vector3.Lerp(reach,high+low,restWeight);
            limit=Mathf.Lerp(limit,upper+lower-.0004f,restWeight);
            var tipIndexRest=18+index;
            var loose=Heading(turn+.13f)*.14f-Vector3.up*.014f;
            p[tipIndexRest]=p[a+2]+Vector3.Lerp(p[tipIndexRest]-p[a+2],loose,restWeight);
        }
        var d = Mathf.Clamp(reach.magnitude, minimum, limit);
        var dir = reach.normalized;
        var prior = _reachDirections[index];
        if (!foot && !braced && prior.sqrMagnitude > .01f)
        {
            var arc = Quaternion.FromToRotation(prior,dir);
            var speed = CloseCombat ? 1350f : Mathf.Lerp(550f,1120f,Mathf.Clamp01((d-.14f)/.27f));
            dir = Quaternion.RotateTowards(Quaternion.identity,arc,speed*Time.deltaTime)*prior;
            dir.Normalize();
        }
        _reachDirections[index] = dir;
        var hint = Vector3.ProjectOnPlane(p[a + 1] - p[a], dir);
        var pole = foot ? Vector3.Cross(p[14]-p[8], p[1]-p[0]).normalized + outside*.28f
                        : outside*.82f - up - forward*.44f;
        if (!foot && CloseCombat)
        {
            var loading=Mathf.Clamp01(Vector3.Dot(dir,Vector3.down));
            pole=Vector3.Lerp(outside*.88f-up-forward*.43f,outside*.86f+Away*.63f,loading);
        }
        var bend = Vector3.ProjectOnPlane(pole,dir) + Vector3.ClampMagnitude(hint, .29f)*(foot ? 4f : 1.65f);
        if (foot && PlantFeet) bend=Vector3.ProjectOnPlane(-Away+outside*.24f,dir);
        if (restWeight>0)
        {
            var relaxed=Vector3.ProjectOnPlane(restBend,dir);
            if (relaxed.sqrMagnitude>.00001f) bend=Vector3.Slerp(bend.normalized,relaxed.normalized,restWeight);
        }
        var last = _poles[index];
        if (prior.sqrMagnitude > .01f) last = Quaternion.FromToRotation(prior,dir)*last;
        last = Vector3.ProjectOnPlane(last,dir);
        if (bend.sqrMagnitude < .008f) bend = last.sqrMagnitude > .01f ? last : Vector3.Cross(dir,up);
        if (bend.sqrMagnitude < .0001f) bend = Vector3.Cross(dir,right);
        bend.Normalize();
        if (last.sqrMagnitude > .01f)
        {
            var angle = Vector3.SignedAngle(last,bend,dir);
            var step = (foot ? 600f : CloseCombat ? 740f : 510f)*Time.deltaTime;
            bend = Quaternion.AngleAxis(Mathf.Clamp(angle,-step,step),dir) * last.normalized;
        }
        var along = (upper * upper - lower * lower + d * d) / (2f * d);
        var offset = Mathf.Sqrt(Mathf.Max(0,upper * upper - along * along));
        if (foot && _grounded)
        {
            var center = shoulder + dir * along;
            var minimumY = _ground[a==8 ? 0 : 1]+.084f;
            var planeUp = Vector3.ProjectOnPlane(Vector3.up,dir);
            if (center.y+bend.y*offset<minimumY && planeUp.sqrMagnitude>.0001f && offset>.001f)
            {
                var v = Mathf.Clamp((minimumY-center.y)/(planeUp.magnitude*offset),-1,1);
                planeUp.Normalize();
                var lateral = Vector3.Cross(dir,planeUp);
                bend = planeUp*v + lateral*(Mathf.Sqrt(1-v*v)*Mathf.Sign(Vector3.Dot(lateral,bend)));
            }
        }
        _poles[index] = bend;
        var tipIndex = 18 + (a - 5) / 3;
        var tip = p[tipIndex] - p[a + 2];
        p[a] = shoulder;
        p[a + 1] = shoulder + dir * along + bend * offset;
        p[a + 2] = shoulder + dir * d;
        p[tipIndex] = p[a + 2] + tip;
    }

    private Vector3 ArmShift(int a, Vector3 target)
    {
        var shoulder = _bones[a].position;
        var length = (_bones[a + 1].position - shoulder).magnitude +
            (_bones[a + 2].position - _bones[a + 1].position).magnitude;
        var reach = target - shoulder;
        return reach - Vector3.ClampMagnitude(reach, length * .957f);
    }

    private void FitContact(Vector3[] points, int joint, Vector3 contact, float weight)
    {
        var delta = joint switch
        {
            4 => contact - Head.position,
            15 => points[15] - _bones[14].position - (points[15] - _bones[14].position).normalized *
                (_bones[15].position - _bones[14].position).magnitude,
            10 or 16 => ArmShift(joint-2, points[joint]),
            7 => ArmShift(5, points[7]),
            13 => ArmShift(11, points[13]),
            _ => (ArmShift(5, points[7]) + ArmShift(11, points[13])) * .5f
        };
        var shift = Vector3.ClampMagnitude(delta, joint == 4 ? .49f : .33f) * weight;
        if (PlantFeet) shift=Vector3.ClampMagnitude(Vector3.ProjectOnPlane(shift,Vector3.up),.135f);
        _bones[0].position += shift;
        if (PlantFeet) return;
        var step = Vector3.ProjectOnPlane(shift, Vector3.up);
        for (var a = 8; a <= 14; a += 6)
        {
            if (joint == 15 && a == 14 || joint==a+2) continue;
            points[a + 1] += step * .7f;
            points[a + 2] += step * .65f;
        }
    }

    internal void Apply(Vector3[] p, bool attacker = false, int joint = 0, Vector3 contact = default, float weight = 0f, bool paired = false, float kick = 0f)
    {
        _hip = _bones[0].localPosition;
        for (var i = 0; i < _bones.Length; i++)
        {
            _rotations[i] = _bones[i].localRotation;
        }
        _saved = true;
        var leftFoot = _bones[10].rotation;
        var rightFoot = _bones[16].rotation;
        _bones[0].position = p[0];
        Orient(0, 2, 8, 14, p);
        Aim(1, 2, p[2] - p[1]);
        var chest = _bones[2];
        var baseFrame = Frame(_bones[3].position - chest.position,
            _bones[11].position - _bones[5].position);
        chest.rotation = Frame(p[3] - p[2], p[11] - p[5]) * Quaternion.Inverse(baseFrame) * chest.rotation;
        var neckAxis=p[4]-p[3];
        var headAxis=p[17]-p[4];
        if (PlantFeet)
        {
            neckAxis=Quaternion.RotateTowards(Quaternion.identity,Quaternion.FromToRotation(Vector3.up,neckAxis),30)*Vector3.up;
            headAxis=Quaternion.RotateTowards(Quaternion.identity,Quaternion.FromToRotation(Vector3.up,headAxis),32)*Vector3.up;
        }
        Aim(3, 4, neckAxis);
        var neck = _bones[4].position - _bones[3].position;
        _bones[4].rotation = Quaternion.FromToRotation(neck, headAxis) * _bones[4].rotation;
        if (attacker)
        {
            if (weight > 0f)
            {
                FitContact(p, joint, contact, weight);
            }
            float Clearance(Vector3 gap, float radius)
            {
                var lateral = Vector3.ProjectOnPlane(gap,Away).sqrMagnitude;
                if (lateral >= radius*radius) return 0f;
                var depth = Vector3.Dot(gap,Away);
                var required = Mathf.Sqrt(radius*radius-lateral);
                return Mathf.Max(0,required - Mathf.Max(0,depth)) - Mathf.Min(0,depth)*Mathf.Clamp01(required/.13f);
            }
            var face = joint == 4 ? .42f - .19f*weight : .42f;
            var space = Clearance(Head.position - VictimHead,face);
            space = Mathf.Max(space, Clearance(Chest - VictimChest,.39f));
            space = Mathf.Max(space, Clearance(Chest - VictimHead,.35f));
            space = Mathf.Max(space, Clearance(Head.position - VictimChest,joint == 4 ? .26f : .34f));
            space = Mathf.Max(space, Clearance(_bones[0].position - VictimHip,.35f));
            _bones[0].position += Away * space;
            if (joint == 15 && weight > 0f)
            {
                p[14] = _bones[14].position;
            }
        }
        if (_grounded)
        {
            var floor = Mathf.Min(_ground[0],_ground[1]);
            var minHip=PlantFeet ? Mathf.Max(_ground[0],_ground[1])+.69f : floor+.118f;
            if (_bones[0].position.y<minHip) _bones[0].position+=Vector3.up*(minHip-_bones[0].position.y);
        }
        var primary = p[Primary];
        var across = (p[11]-p[5]).normalized;
        for (var limb = 0; limb < 4; limb++)
        {
            var a = 5 + (limb+(Primary==13 ? 2 : 0))%4*3;
            var support = a==5 ? LeftHold : RightHold;
            if (a+2 == 20-Primary && Shaft.sqrMagnitude > .01f && support > 0)
            {
                var delta = _bones[Primary].position - primary;
                var reach = p[a+2] + delta - _bones[a].position;
                var span = (_bones[a+1].position-_bones[a].position).magnitude +
                    (_bones[a+2].position-_bones[a+1].position).magnitude;
                var alongShaft = Vector3.Dot(reach,Shaft);
                var room = Mathf.Sqrt(Mathf.Max(0,span*span*.965f-Vector3.ProjectOnPlane(reach,Shaft).sqrMagnitude));
                var slide = Mathf.Clamp(Mathf.Clamp(alongShaft,-room,room)-alongShaft,-.06f,.10f);
                var adjust = (delta+Shaft*slide)*support;
                p[a+2] += adjust;
                p[a==5 ? 18 : 20] += adjust;
                p[a+1] += adjust*.5f;
            }
            var end = _bones[a + 2];
            var foot = a == 8 || a == 14;
            var arm = !foot && (paired || attacker);
            if (arm && _poles[(a-5)/3].sqrMagnitude > .01f)
            {
                for (var j = a; j <= a+2; j++) _bones[j].localRotation = _lastArm[j];
            }
            if (paired || (kick > 0f && foot) || (attacker && !(joint == 15 && a == 14 && weight > 0f)))
            {
                var locked = joint == 2 || joint == 4 || joint == a + 2;
                Reach(a,p,paired ? Mathf.Max(.64f,support) : Mathf.Max(support,locked ? weight : 0f),across);
            }
            var previous = end.rotation;
            var axis = end.position - _bones[a + 1].position;
            var upper = _bones[a];
            var mid = _bones[a + 1];
            Aim(a, a + 1, p[a + 1] - p[a]);
            var along = (mid.position - upper.position).normalized;
            var bend = Vector3.ProjectOnPlane(end.position - mid.position, along);
            var target = Vector3.ProjectOnPlane(p[a + 2] - p[a + 1], along);
            if (bend.sqrMagnitude > .0004f && target.sqrMagnitude > .0004f)
            {
                var limit = arm ? 620f*Time.deltaTime : 65f;
                var twist = Mathf.Clamp(Vector3.SignedAngle(bend, target, along), -limit, limit);
                upper.rotation = Quaternion.AngleAxis(twist, along) * upper.rotation;
            }
            Aim(a + 1, a + 2, p[a + 2] - p[a + 1]);
            var tip = p[18 + (a - 5) / 3] - p[a + 2];
            if (foot)
            {
                var falling = attacker ? 0f : Mathf.Clamp01((.44f - (p[0].y - p[a + 2].y)) * 2.7f);
                var planted = a == 8 ? leftFoot : rightFoot;
                if (_grounded)
                {
                    var side = a==8 ? 0 : 1;
                    var contactWeight = Mathf.SmoothStep(1,0,(end.position.y-_ground[side]-.12f)/.18f);
                    planted = Quaternion.Slerp(Quaternion.identity,Quaternion.FromToRotation(Vector3.up,_normal[side]),contactWeight)*planted;
                    falling *= 1-contactWeight;
                }
                end.rotation = Quaternion.Slerp(planted, previous, a == 8 && kick > 0 ? kick : falling);
                if (Release>0)
                {
                    var outward=Vector3.ProjectOnPlane(across,Vector3.up).normalized*(a==8 ? -1 : 1);
                    var sole=(end.position-mid.position).normalized;
                    var turn=Quaternion.FromToRotation(Vector3.down,sole);
                    var relax=Quaternion.AngleAxis((a==8 ? 1 : -1)*(14+RestVariant%5*5),sole);
                    var toSide=Quaternion.FromToRotation(Vector3.up,(Vector3.up+outward*.32f).normalized);
                    end.rotation=Quaternion.Slerp(end.rotation,toSide*relax*turn*planted,Mathf.SmoothStep(0,1,Release));
                }
                if (Gait != null && Stride>0)
                {
                    var animatedFoot = end.rotation;
                    var animatedKnee = mid.rotation;
                    var slope = Mathf.Abs(_ground[a==8 ? 0 : 1]-_bones[0].position.y + Gait[0].position.y-Gait[a+2].position.y+.095f);
                    var grounded = Mathf.SmoothStep(1,0,(p[a+2].y-_ground[a==8 ? 0 : 1]-.13f)/.13f);
                    var native = Stride*(1-grounded*Mathf.SmoothStep(0,1,(slope-.018f)/.12f));
                    upper.rotation = Quaternion.Slerp(upper.rotation,Gait[a].rotation,native);
                    mid.rotation = Quaternion.Slerp(animatedKnee,Gait[a+1].rotation,native);
                    end.rotation = Quaternion.Slerp(animatedFoot,Gait[a+2].rotation,Stride);
                }
            }
            else if (arm)
            {
                var handAxis = attacker ? Vector3.left : _handAxis[a == 5 ? 0 : 1];
                var forearm = (end.position-mid.position).normalized;
                var wristDir = Quaternion.RotateTowards(Quaternion.identity,
                    Quaternion.FromToRotation(forearm,tip.sqrMagnitude > .0001f ? tip : forearm), attacker ? 54f : 38f) * forearm;
                end.rotation = Quaternion.FromToRotation(end.rotation*handAxis,wristDir)*end.rotation;
                for (var j = a; j <= a+2; j++) _lastArm[j] = _bones[j].localRotation;
            }
            else if (axis.sqrMagnitude > .00001f && tip.sqrMagnitude > .00001f)
            {
                end.rotation = Quaternion.FromToRotation(axis, tip) * previous;
            }
        }
    }
}

internal sealed class DemonPose
{
    internal Vector3 ImpactPoint { get; private set; }
    private readonly Transform _root;
    private readonly Transform _spine;
    private readonly Transform _neck;
    private readonly Transform _jaw;
    internal Vector3 Face => _jaw.position;
    private readonly Vector3 _rest;
    private readonly float _floor;
    private readonly Quaternion _basis;
    private readonly float _size;
    private readonly bool _boss;
    private readonly List<(Transform Bone, Quaternion Rotation)> _restPose = new();
    private readonly List<(Transform Upper, Transform Mid, Transform Tip, Vector3 Neutral, float Side, bool Front)> _legs = new();

    internal DemonPose(Transform root, bool boss)
    {
        _root = root;
        _rest = root.position;
        _floor = root.root.position.y;
        _basis = root.parent.rotation;
        _boss = boss;
        var joints = new Dictionary<string, Transform>();
        foreach (var bone in root.GetComponentsInChildren<Transform>(true))
        {
            joints[bone.name] = bone;
        }
        _spine = joints["spine_C0_0_jnt"];
        _neck = joints["neck_C0_0_jnt"];
        _jaw = joints["jaw_C0_0_jnt"];
        _size = (_neck.position - _spine.position).magnitude / .72f;
        foreach (var bone in new[] { _spine, _neck, _jaw })
        {
            _restPose.Add((bone, bone.localRotation));
        }
        foreach (var prefix in new[] { "legFront_L0_", "legFront_R0_", "legBack_L0_", "legBack_R0_" })
        {
            var upper = joints[prefix + "0_jnt"];
            var mid = joints[prefix + "1_jnt"];
            var tip = joints[prefix + "end_jnt"];
            _legs.Add((upper, mid, tip, tip.position, prefix.Contains("_L") ? -1 : 1, prefix.StartsWith("legFront")));
            _restPose.Add((upper, upper.localRotation));
            _restPose.Add((mid, mid.localRotation));
        }
        RLog.Msg($"[MoreThanLittleThings] Demon rig: {_legs.Count} legs, size {_size:F2}.");
    }

    private static void Place(Transform upper, Transform mid, Transform tip, Vector3 goal, Vector3 pole)
    {
        var a = (mid.position - upper.position).magnitude;
        var b = (tip.position - mid.position).magnitude;
        var axis = goal - upper.position;
        var length = Mathf.Clamp(axis.magnitude, Mathf.Abs(a - b) + .01f, a + b - .005f);
        var n = axis.normalized;
        var along = (length * length + a * a - b * b) / (2 * length);
        var height = Mathf.Sqrt(Mathf.Max(0, a * a - along * along));
        var bend = Vector3.ProjectOnPlane(pole, n).normalized;
        var knee = n * along + bend * height;
        upper.rotation = Quaternion.FromToRotation(mid.position - upper.position, knee) * upper.rotation;
        mid.rotation = Quaternion.FromToRotation(tip.position - mid.position, n * length - knee) * mid.rotation;
    }

    internal void Pose(float frame, int[] hits, Vector3 contact, float grab, float cry, Vector3 head)
    {
        foreach (var (bone, rotation) in _restPose)
        {
            bone.localRotation = rotation;
        }
        var last = frame > (hits[0] + hits[1]) * .5f;
        var d = frame - hits[last ? 1 : 0];
        var side = last ? -1f : 1f;
        float Ease(float from, float to) => Mathf.SmoothStep(0, 1, (d - from) / (to - from));
        var coil = Ease(-20, -8) - Ease(-8, 0);
        var drive = Ease(-8, 0) - Ease(5, 18);
        var follow = Ease(0, 6) - Ease(6, 19);
        var heave = Mathf.Sin(frame * .155f) + cry * Mathf.Sin(frame * 1.7f) * .29f;
        var prowl = Mathf.SmoothStep(0,1,(frame+100f)/67f);
        var rear = _boss ? Mathf.SmoothStep(0,1,(frame-56)/29f) * Mathf.SmoothStep(1,0,(frame-90)/14f) : 0f;
        var pin = _boss ? Mathf.SmoothStep(0,1,(frame-101)/5f) * Mathf.SmoothStep(1,0,(frame-125)/28f) : 0f;
        var drag = _boss ? 0f : Mathf.SmoothStep(0,1,(frame-48)/16f) * Mathf.SmoothStep(1,0,(frame-73)/10f);
        var dist = (_boss ? 2.56f - .33f * pin : 1.31f - .205f * grab - .19f * drag) + (1-prowl)*(_boss ? 2.2f : .62f);
        var stance = _rest - _basis * Vector3.forward * dist;
        var plant = stance;
        plant.y = _floor;
        if (Physics.Raycast(plant + Vector3.up * 1.2f,Vector3.down,out var ground,2.4f,Construction.Utils.Layers.GroundMask,QueryTriggerInteraction.Ignore))
            stance.y += ground.point.y - _floor;
        _root.position = stance + _basis * new Vector3(side * (.11f * coil - .06f * drive),
            -.108f + .212f * grab + .27f * rear - .135f * pin - .133f * drag + heave * .022f - .093f * coil - .146f * follow, .265f * drive - .11f * coil) * _size;
        var pitch = -19f * rear + 17f * pin + 13f * drag -9f * grab -15f * coil + 14f * drive + 18f * follow + 2f * heave;
        _spine.rotation = _basis * Quaternion.Euler(pitch, side * (17f * drive - 12f * coil), side * (11f * coil - 9f * drive))
            * Quaternion.Inverse(_basis) * _spine.rotation;
        _neck.rotation = _basis * Quaternion.Euler((_boss ? 21f : 2f) - pitch * .56f+4f*(Ease(3,9)-Ease(9,18)), _boss ? 0f : 9f * heave, side*4f*(Ease(-5,2)-Ease(2,11)))
            * Quaternion.Inverse(_basis) * _neck.rotation;
        _jaw.rotation = Quaternion.AngleAxis(9f + (_boss ? (39f+4f*heave)*Ease(17,26)*(1f-Ease(76,96)) : 35f * cry) + 27f * coil + 16f * drive, _basis * Vector3.right) * _jaw.rotation;
        if (_boss)
        {
            var scream = Ease(7,26)*(1-Ease(78,102));
            var press = Mathf.Max(drive,pin);
            var towards = _basis * Vector3.forward;
            var extra = 0f;
            foreach (var (upper,mid,tip,_,sign,front) in _legs)
            {
                if (!front || (!last && sign != side)) continue;
                var span = (mid.position-upper.position).magnitude+(tip.position-mid.position).magnitude;
                var miss = (contact-upper.position).magnitude - span*.975f;
                extra = Mathf.Max(extra,miss);
            }
            var shift = towards * (press*Mathf.Min(extra,.33f));
            _root.position += shift;
            stance += shift;
            if (scream>0f)
            {
                var jawGoal = head-towards*.69f+Vector3.up*(.47f+heave*.04f);
                var down = Quaternion.FromToRotation(towards,head-_jaw.position);
                _neck.rotation = Quaternion.RotateTowards(Quaternion.identity,down,32f*scream)*_neck.rotation;
                var lean = Vector3.ClampMagnitude(jawGoal-_jaw.position,1.5f)*scream;
                _root.position += lean;
                stance += Vector3.ProjectOnPlane(lean,Vector3.up)*.71f;
            }
        }
        else
        {
            var away = _basis * Vector3.back;
            var separation = Vector3.Dot(_jaw.position - head,away);
            var clearance = Mathf.Max(0,.58f-separation);
            _root.position += away * clearance;
            stance += away * clearance;
        }
        var pair = Vector3.zero;
        foreach (var (upper, mid, tip, rest, sign, front) in _legs)
        {
            var planted = rest + stance - _rest;
            var cast = planted;
            cast.y = _floor+1.3f;
            if (Physics.Raycast(cast,Vector3.down,out var surface,2.6f,Construction.Utils.Layers.GroundMask,QueryTriggerInteraction.Ignore))
                planted.y = surface.point.y + Mathf.Clamp(rest.y-_floor,.025f*_size,.096f*_size);
            var goal = planted;
            if (front && (sign == side || _boss && last))
            {
                var lift = Ease(-17, -6);
                var raised = stance + _basis * new Vector3(sign * .71f, 1.66f, .63f) * _size;
                goal = Vector3.Lerp(goal, raised, lift);
                var strike = contact + _basis * Vector3.right * sign * (_boss && last ? .094f : .015f);
                goal = Vector3.Lerp(goal, strike, Ease(-6, 0));
                var land = planted + _basis * new Vector3(-.19f * sign, 0, .24f) * _size;
                goal = Vector3.Lerp(goal, land, Ease(1, 8));
                goal = Vector3.Lerp(goal, planted, Ease(9, 20));
            }
            if (prowl < 1f)
            {
                var gait = Mathf.Sin(prowl * Mathf.PI * 4) * sign * (front ? 1f : -1f);
                goal += _basis * new Vector3(0,.16f*Mathf.Max(0,gait),.21f*gait)*_size;
            }
            if (front && _boss)
            {
                goal += _basis * new Vector3(sign*.16f,.48f,-.16f)*rear*_size;
                goal = Vector3.Lerp(goal,contact + _basis * Vector3.right * sign*.13f,pin);
            }
            if (front && !_boss && sign > 0)
            {
                goal = Vector3.Lerp(goal,contact + _basis * new Vector3(.13f,-.22f,0),drag);
            }
            if (front && grab > 0f)
            {
                goal = Vector3.Lerp(goal, contact + _basis * new Vector3(.126f * sign, .036f, .015f), grab);
            }
            var pole = _basis * new Vector3(sign * .68f, .05f, front ? -.9f : 1f);
            Place(upper, mid, tip, goal, pole);
            if (front)
            {
                pair += tip.position*.5f;
                if (sign == side) ImpactPoint = tip.position;
            }
        }
        if (_boss && last) ImpactPoint = pair;
    }
}

internal sealed class ExecutionActor : IDisposable
{
    private readonly GameObject _stage = new("MTLT Execution Preview");
    private ExecutionRig? _rig;
    private DemonPose? _demon;
    private CreatureExecution? _creature;
    internal void PoseCreature(float frame,int[] hits,int nearest,ExecutionRig player,Vector3 contact,float escape=-1,float struggle=0)
    {
        _creature!.EscapeTime=escape;
        _creature.Struggle=struggle;
        _creature.Pose(frame,hits,nearest,player,contact);
        ImpactPoint=_creature.Impact;
    }
    internal Vector3 ImpactPoint { get; private set; }
    internal float HeightOffset { get; private set; }
    internal Vector3 ClearView(Vector3 eye) => _creature!.ClearView(eye);
    internal Vector3 Face => _creature?.Face ?? _demon?.Face ?? _rig!.Head.position;
    internal Vector3 Center => _creature?.Center ?? _demon?.Face ?? _rig!.Chest;
    internal void Ground(Vector3[] track,float floor) => _rig!.Ground(track,floor);
    internal void Hold(float left, float right, Vector3 shaft = default, int primary = 13)
    {
        _rig!.LeftHold = left;
        _rig.RightHold = right;
        _rig.Shaft = shaft;
        _rig.Primary = primary;
    }
    internal void SetVictim(ExecutionRig player)
    {
        _rig!.VictimHead = player.Head.position;
        _rig.VictimChest = player.Chest;
        _rig.VictimHip = player.Point(0);
        _rig.Away = -_stage.transform.forward;
    }
    internal void Watch(Vector3 target, Vector3 angles, float anger, float open) =>
        _rig!.Watch(target, _stage.transform.forward, angles, anger, open);
    internal void RiseFromFlop(float t) => _creature!.RiseFromFlop(t);
    internal Transform? Hip => _rig?.Wrist(0);
    internal Transform Wrist(int n) => _rig!.Wrist(n);
    internal Transform Stage => _stage.transform;
    private Vector3 _position;
    private Quaternion _rotation;
    internal void BreakAway(Vector3 forward,Vector3 right,float t,bool mounted,bool burning)
    {
        if (burning)
        {
            var stumble=Mathf.SmoothStep(0,1,(t-.12f)/.41f);
            Stage.rotation=_rotation;
            Stage.position=_position+forward*(.28f*stumble);
            return;
        }
        var push=Mathf.SmoothStep(0,1,(t-.09f)/.38f);
        var outwards=mounted ? (forward+right*1.25f).normalized : forward;
        var roll=Quaternion.AngleAxis((mounted ? 69f : 26f)*push,Vector3.Cross(Vector3.up,outwards));
        var jump=mounted ? .52f*Mathf.Sin(push*Mathf.PI) : .16f*Mathf.Sin(push*Mathf.PI);
        var pivot=_position+_rotation*new Vector3(0,0,mounted ? 1.46f : 0);
        Stage.rotation=roll*_rotation;
        Stage.position=pivot+roll*(_position-pivot)+outwards*(push*(mounted ? 1.42f : .98f))+Vector3.up*jump;
    }

    internal void Recoil(Vector3 away, float elapsed, bool topple)
    {
        var step = Mathf.SmoothStep(0, 1, elapsed / .22f);
        var stagger = Mathf.Sin(Mathf.PI * Mathf.Clamp01(elapsed / ExecutionPreview.StaggerSeconds));
        if (topple)
        {
            var roll=Mathf.SmoothStep(0,1,elapsed/.54f);
            var side=_rotation*Vector3.right;
            if (Vector3.Dot(side,away)<0) side=-side;
            var turn=Quaternion.AngleAxis(77f*roll,Vector3.Cross(Vector3.up,side));
            var pivot=_position+Vector3.up*.93f;
            _stage.transform.position=pivot+turn*(_position-pivot)+side*(1.84f*roll)+Vector3.up*(.28f*Mathf.Sin(roll*Mathf.PI));
            _stage.transform.rotation=turn*_rotation;
            return;
        }
        var tilt = Quaternion.AngleAxis(15f * stagger, Vector3.Cross(Vector3.up, away));
        _stage.transform.position = _position + away * (.61f * step) - Vector3.up * (.086f * stagger);
        _stage.transform.rotation = tilt * _rotation;
    }

    internal void Create(VailActorTypeId type, Vector3 origin, Quaternion facing,float leadRate,float rate,Transform? live=null)
    {
        _position = _stage.transform.position = origin;
        _rotation = _stage.transform.rotation = facing;
        if (!ExecutionRig.CopyBody(type, _stage.transform, out var skeleton,live:live))
        {
            throw new InvalidOperationException($"Cannot load {type} preview model.");
        }
        if (skeleton != null)
        {
            _demon = new DemonPose(skeleton, type == VailActorTypeId.DemonBoss);
            return;
        }
        if (CreatureExecution.PathFor(type)!=null)
        {
            _creature=new CreatureExecution(type,Stage,ActorTools.GetPrefab(type).transform,leadRate,rate);
            return;
        }
        _rig = ExecutionRig.Bind(_stage.transform) ?? throw new InvalidOperationException($"Cannot bind {type} skin.");
        _rig.PlantFeet=type==VailActorTypeId.Frank;
        _rig.CloseCombat=type is VailActorTypeId.Carl or VailActorTypeId.Elise;
        _rig.BindHands(_stage.transform);
        HeightOffset = _rig.HeightOffset;
        var opening = type switch
        {
            VailActorTypeId.HeavyMale => "HeavyMaleCannibalWalk",
            VailActorTypeId.Igor => "MaleCannibalChargeAttackAgitated",
            VailActorTypeId.Eddy => "MaleCannibalRunAggressive",
            _ => null
        };
        if (opening==null) return;
        var prefab = ActorTools.GetPrefab(type).transform;
        foreach (var animator in prefab.GetComponentsInChildren<Animator>(true))
        {
            var controller = animator.runtimeAnimatorController;
            if (controller == null) continue;
            foreach (var clip in controller.animationClips)
            {
                if (clip==null || clip.name!=opening) continue;
                var path = "";
                for (var t=animator.transform;t!=prefab;t=t.parent)
                    path = t.name+(path.Length>0 ? "/"+path : "");
                var source = path.Length==0 ? Stage : Stage.Find(path);
                if (source==null || !Wrist(0).IsChildOf(source)) continue;
                _motion = clip;
                _sample = new GameObject("Gait");
                _sample.transform.SetParent(source,false);
                var copied = new Dictionary<int,Transform> { [source.GetInstanceID()] = _sample.transform };
                Transform Joint(Transform bone)
                {
                    var id = bone.GetInstanceID();
                    if (copied.TryGetValue(id,out var mapped)) return mapped;
                    var clone = new GameObject(bone.name).transform;
                    clone.SetParent(Joint(bone.parent),false);
                    clone.localPosition = bone.localPosition;
                    clone.localRotation = bone.localRotation;
                    clone.localScale = bone.localScale;
                    copied.Add(id,clone);
                    return clone;
                }
                for (var i=0;i<17;i++) _motionBones[i] = Joint(Wrist(i));
                var sampler=_sample.AddComponent<Animator>();
                sampler.fireEvents=false;
                sampler.applyRootMotion=false;
                sampler.cullingMode=AnimatorCullingMode.AlwaysAnimate;
                _rig.Gait = _motionBones;
                RLog.Msg($"[MoreThanLittleThings] {type} gait: {clip.name} ({clip.length:F2}s).");
                return;
            }
        }
        RLog.Warning($"[MoreThanLittleThings] No {opening} in the {type} controller.");
    }

    private AnimationClip? _motion;
    private GameObject? _sample;
    private readonly Transform[] _motionBones = new Transform[17];

    private float _strideFloor = float.PositiveInfinity;

    internal void Locomotion(Vector3[] points,float elapsed,float blend,float floor,bool walk)
    {
        _rig!.Stride = 0;
        var motion = _motion;
        if (motion==null || _sample==null || blend<=0) return;
        var time = motion.name=="MaleCannibalChargeAttackAgitated"
            ? Mathf.Min(elapsed*1.225f,motion.length-.001f)
            : Mathf.Repeat(elapsed*(walk ? 1.16f : 1f),motion.length);
        try
        {
            if (float.IsPositiveInfinity(_strideFloor))
            {
                var minStride = float.PositiveInfinity;
                var maxStride = float.NegativeInfinity;
                for (var i=0;i<16;i++)
                {
                    motion.SampleAnimation(_sample,motion.length*i/16f);
                    var separation = Vector3.Dot(_motionBones[10].position-_motionBones[16].position,Stage.forward);
                    minStride = Mathf.Min(minStride,separation);
                    maxStride = Mathf.Max(maxStride,separation);
                    var ankle = Mathf.Min(_motionBones[10].position.y,_motionBones[16].position.y);
                    _strideFloor = Mathf.Min(_strideFloor,ankle);
                }
                if (maxStride-minStride<.1f)
                {
                    RLog.Warning($"[MoreThanLittleThings] {motion.name} had no usable stride. Skipping gait blend.");
                    _motion = null;
                    return;
                }
                RLog.Msg($"[MoreThanLittleThings] {motion.name} sampled stride range {maxStride-minStride:F2} m.");
            }
            motion.SampleAnimation(_sample,time);
        }
        catch (Exception error)
        {
            RLog.Warning($"[MoreThanLittleThings] Could not sample {motion.name}: {error}");
            _motion = null;
            return;
        }
        _rig.Stride = blend;
        var pelvis = _motionBones[0].position;
        var root = points[0];
        root.y = floor+.102f+pelvis.y-_strideFloor;
        for (var i=0;i<17;i++)
        {
            var target = root+(_motionBones[i].position-pelvis);
            points[i] = Vector3.Lerp(points[i],target,blend);
        }
        points[17] = points[4]+(points[4]-points[3]).normalized*.205f;
        points[18] = points[7]+(points[7]-points[6]).normalized*.145f;
        points[20] = points[13]+(points[13]-points[12]).normalized*.145f;
    }

    internal void Down(Vector3[] points)
    {
        _rig!.Restore();
        _rig.Apply(points,paired:true);
        _rig.Grip(.14f,.14f);
    }

    internal void Pose(Vector3[] points, float grip, int joint, Vector3 contact, float weight, float? rightGrip = null)
    {
        _rig!.Restore();
        _rig.Apply(points, true, joint, contact, weight);
        _rig.Grip(grip,rightGrip ?? grip);
        ImpactPoint = _rig.ImpactPoint(joint, _stage.transform.forward);
    }

    internal static Vector3 Claw(int h) => h==7 ? new Vector3(-.283f,.032f,.034f) : new Vector3(-.274f,.026f,-.033f);

    internal void ClawContact(int joint,Vector3 left,Vector3 right,float leftDrive,float rightDrive)
    {
        Vector3 Thrust(int h,Vector3 target,float drive)
        {
            var wrist=Wrist(h);
            var tip=wrist.TransformPoint(Claw(h));
            if (drive<=0) return tip;
            var aim=target-wrist.position;
            if (aim.sqrMagnitude>.001f)
            {
                var rotation=Quaternion.FromToRotation(tip-wrist.position,aim);
                wrist.rotation=Quaternion.RotateTowards(Quaternion.identity,rotation,64f*drive)*wrist.rotation;
            }
            return wrist.TransformPoint(Claw(h));
        }
        var l=Thrust(7,left,leftDrive);
        var r=Thrust(13,right,rightDrive);
        ImpactPoint=joint==2 ? (l+r)*.5f : joint==7 ? l : r;
    }

    internal void PoseDemon(float frame, int[] hits, Vector3 contact, float grab, float cry, Vector3 head)
    {
        _demon!.Pose(frame, hits, contact, grab, cry, head);
        ImpactPoint = _demon.ImpactPoint;
    }

    internal void Burst(Vector3 point, Quaternion facing, float side, float strength=1f,bool crush=false)
    {
        var count=crush ? 6 : 1;
        for (var i=0;i<count;i++)
        {
            var sign=i%2==0 ? side : -side;
            var dir=facing*new Vector3(sign,crush ? .17f : .36f,crush ? (i/2-1)*.44f : .45f);
            var at=crush ? point+facing*new Vector3(sign*.69f,.055f,(i/2-1)*.41f) : point;
            Sons.Weapon.ImpactEffectManager.SpawnBlood(at,Quaternion.LookRotation(dir),dir*(strength*2.4f),false);
        }
    }

    private readonly List<(Transform Piece,Vector3 Velocity)> _soil=new();
    private Material? _groundMaterial;
    private Vector3 _slam;
    private float _slamTime;

    internal void Slam(Vector3 point)
    {
        if (!Physics.Raycast(point+Vector3.up,Vector3.down,out var hit,2.6f,Construction.Utils.Layers.GroundMask,QueryTriggerInteraction.Ignore)) return;
        var surface=UnderfootSurfaceDetector.GetSurfaceType(hit.collider);
        if (surface is not (UnderfootSurfaceDetector.SurfaceType.Sand or UnderfootSurfaceDetector.SurfaceType.Snow or
            UnderfootSurfaceDetector.SurfaceType.Grass or UnderfootSurfaceDetector.SurfaceType.Leaves or
            UnderfootSurfaceDetector.SurfaceType.Dirt or UnderfootSurfaceDetector.SurfaceType.Mud or UnderfootSurfaceDetector.SurfaceType.Gravel)) return;
        _groundMaterial=new Material(Shader.Find("HDRP/Lit"));
        _groundMaterial.SetColor("_BaseColor",surface switch {
            UnderfootSurfaceDetector.SurfaceType.Snow => new Color(.81f,.85f,.89f),
            UnderfootSurfaceDetector.SurfaceType.Sand => new Color(.54f,.41f,.24f),
            _ => new Color(.16f,.095f,.04f)
        });
        _slam=hit.point;
        _slamTime=Time.time;
        for (var i=0;i<22;i++)
        {
            var obj=GameObject.CreatePrimitive(PrimitiveType.Sphere);
            obj.GetComponent<Collider>().enabled=false;
            obj.GetComponent<MeshRenderer>().sharedMaterial=_groundMaterial;
            obj.transform.SetParent(Stage,false);
            obj.transform.position=_slam;
            var a=2.4f*i;
            var speed=1.35f+i%7*.31f;
            _soil.Add((obj.transform,new Vector3(speed*Mathf.Cos(a),1.1f+i%5*.41f,speed*Mathf.Sin(a))));
        }
    }

    internal void UpdateBlood()
    {
        if (_soil.Count>0)
        {
            var age=Time.time-_slamTime;
            foreach (var (piece,velocity) in _soil)
            {
                var p=_slam+velocity*age-Vector3.up*(age*age*4.905f);
                if (p.y<_slam.y) piece.gameObject.SetActive(false);
                piece.position=p;
                piece.localScale=new Vector3(.033f,.013f,.057f)*((1-Mathf.Clamp01(age/.57f))/Stage.lossyScale.x);
                piece.rotation=Quaternion.LookRotation(velocity)*Quaternion.Euler(560*age,0,35);
            }
            if (age>.57f) _soil.Clear();
        }

    }

    public void Dispose()
    {
        _creature?.Dispose();
        if (_stage != null)
        {
            _stage.SetActive(false);
            Object.Destroy(_stage);
        }
        if (_groundMaterial!=null) Object.Destroy(_groundMaterial);
    }
}
