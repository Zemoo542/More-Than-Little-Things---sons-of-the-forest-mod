using System;
using System.Collections.Generic;
using System.IO;
using Il2CppInterop.Runtime;
using RedLoader;
using RedLoader.Utils;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using Object = UnityEngine.Object;

namespace MoreThanLittleThings.Modules;

internal sealed partial class ExecutionEffects : IDisposable
{
    private static readonly Dictionary<string, MeshFilter> Models = new();
    private static FMOD.Sound _echo;
    private static FMOD.Sound _struggle;

    internal static FMOD.Channel Struggle(Vector3 at)
    {
        if (!FMOD_StudioSystem.TryGetInstance(out var studio)) return default;
        var core = studio.CoreSystem;
        if (!_struggle.hasHandle())
        {
            var file = Path.Combine(LoaderEnvironment.ModsDirectory,ModMain.ModName,"Sounds","execution_struggle.wav");
            var result = core.createSound(file,FMOD.MODE.CREATESAMPLE | FMOD.MODE._3D | FMOD.MODE.LOOP_OFF,out _struggle);
            if (result!=FMOD.RESULT.OK)
            {
                RLog.Warning($"[MoreThanLittleThings] Could not load struggle sound: {result}");
                return default;
            }
        }
        if (core.playSound(_struggle,default,true,out var channel)!=FMOD.RESULT.OK)
        {
            RLog.Warning("[MoreThanLittleThings] Could not start struggle sound.");
            return default;
        }
        var point = new FMOD.VECTOR {x=at.x,y=at.y,z=at.z};
        var velocity = default(FMOD.VECTOR);
        channel.set3DAttributes(ref point,ref velocity);
        channel.set3DMinMaxDistance(3f,24f);
        channel.setVolume(.68f);
        channel.setPaused(false);
        return channel;
    }
    private static FMOD.Channel _channel;
    private static FMOD.Studio.Bus _muted;
    private readonly Transform _prop;
    private readonly int _index;
    private readonly float _length;
    private readonly List<Transform> _burn = new();
    private Material? _material;
    private Mesh? _knife;
    private Texture2D? _clean;
    private Texture2D? _stained;
    private Texture2D? _steelMask;
    private Texture2D? _bloodMask;

    private void Knife()
    {
        using var stream = typeof(ExecutionEffects).Assembly.GetManifestResourceStream("MoreThanLittleThings.KitchenKnife")!;
        using var input = new BinaryReader(stream);
        var count = input.ReadInt32();
        var positions = new Vector3[count];
        var normals = new Vector3[count];
        var uv = new Vector2[count];
        var indices = new int[count];
        for (var i=0;i<count;i++)
        {
            positions[i] = new Vector3(input.ReadSingle(),input.ReadSingle(),input.ReadSingle());
            normals[i] = new Vector3(input.ReadSingle(),input.ReadSingle(),input.ReadSingle());
            uv[i] = new Vector2(input.ReadSingle(),input.ReadSingle());
            indices[i] = i;
        }
        Texture2D Texture(bool linear=false)
        {
            var tex = new Texture2D(2,2,TextureFormat.RGBA32,true,linear);
            if (!ImageConversion.LoadImage(tex,input.ReadBytes(input.ReadInt32()),true))
            {
                Object.Destroy(tex);
                throw new InvalidDataException("Could not read kitchen knife texture.");
            }
            return tex;
        }
        _clean = Texture();
        _stained = Texture();
        _steelMask = Texture(true);
        _bloodMask = Texture(true);
        _knife = new Mesh {name="Puffton kitchen knife",vertices=positions,normals=normals,uv=uv,triangles=indices};
        _material = new Material(Shader.Find("HDRP/Lit"));
        _material.SetTexture("_BaseColorMap",_clean);
        _material.SetTexture("_MaskMap",_steelMask);
        _material.EnableKeyword("_MASKMAP");
        _material.SetFloat("_MetallicRemapMin",0f);
        _material.SetFloat("_MetallicRemapMax",1f);
        _material.SetFloat("_SmoothnessRemapMin",0f);
        _material.SetFloat("_SmoothnessRemapMax",1f);
        _prop.gameObject.AddComponent<MeshFilter>().sharedMesh = _knife;
        _prop.gameObject.AddComponent<MeshRenderer>().sharedMaterial = _material;
    }

    internal void Stain()
    {
        _material!.SetTexture("_BaseColorMap",_stained);
        _material.SetTexture("_MaskMap",_bloodMask);
    }
    internal float Reach => _length;
    internal Vector3 Tip => _prop.position + _prop.up * _length;

    internal static void Ring()
    {
        if (!FMOD_StudioSystem.TryGetInstance(out var studio))
        {
            return;
        }
        var core = studio.CoreSystem;
        if (!_echo.hasHandle())
        {
            var file = Path.Combine(LoaderEnvironment.ModsDirectory, ModMain.ModName, "Sounds", "execution_echo.wav");
            var result = core.createSound(file, FMOD.MODE.CREATESAMPLE | FMOD.MODE._2D | FMOD.MODE.LOOP_OFF, out _echo);
            if (result != FMOD.RESULT.OK)
            {
                RLog.Warning($"[MoreThanLittleThings] Could not load demon echo: {result}");
                return;
            }
        }
        StopRing();
        if (core.playSound(_echo, default, true, out _channel) == FMOD.RESULT.OK)
        {
            FadeRing(1);
            if (studio.System.getBus("bus:/",out var master)==FMOD.RESULT.OK &&
                master.getMute(out var muted)==FMOD.RESULT.OK && !muted && master.setMute(true)==FMOD.RESULT.OK)
                _muted = master;
            if (_channel.setPaused(false)!=FMOD.RESULT.OK)
            {
                StopRing();
                RLog.Warning("[MoreThanLittleThings] Failed to start demon ringing.");
                return;
            }
            RLog.Msg("[MoreThanLittleThings] Demon ringing started.");
        }
        else
        {
            RLog.Warning("[MoreThanLittleThings] Could not start the demon ringing channel.");
        }
    }

    internal static void FadeRing(float gain)
    {
        if (_channel.hasHandle()) _channel.setVolume(1.28f*gain);
    }

    internal static void StopRing()
    {
        if (_muted.isValid())
        {
            if (_muted.setMute(false)!=FMOD.RESULT.OK) RLog.Warning("[MoreThanLittleThings] Could not restore the game mix.");
            _muted = default;
        }
        if (_channel.hasHandle())
        {
            _channel.stop();
            _channel = default;
        }
    }

    internal static void ClearAudio()
    {
        StopRing();
        if (_struggle.hasHandle())
        {
            _struggle.release();
            _struggle = default;
        }
        if (_echo.hasHandle())
        {
            _echo.release();
            _echo = default;
        }
    }

    internal ExecutionEffects(int index, Transform stage)
    {
        _index = index;
        _prop = new GameObject("Execution prop").transform;
        _prop.SetParent(stage, false);
        _prop.localScale = Vector3.one / stage.lossyScale.x;
        if (index==9)
        {
            _length = .261f;
            Knife();
            return;
        }
        var (name, length, grip) = index switch
        {
            0 => ("HeavyEnemyClub", 1.035f, .284f),
            1 => ("HeadScreamEffigyCutA", .48f, -.37f),
            3 => ("CraftedSpear", 1.66f, .808f),
            _ => ("MolotovCocktailBottleLOD0", .312f, .156f)
        };
        _length = index==0 ? length*.812f-grip : length-grip;
        if (index==1) Attach("Stick",1.06f,.445f,Vector3.forward);
        Attach(name,length,grip,index==3 ? Vector3.forward : Vector3.up);
    }

    private void Attach(string name,float length,float grip,Vector3 axis)
    {
        if (!Models.TryGetValue(name, out var source) || source == null)
        {
            foreach (var found in Resources.FindObjectsOfTypeAll(Il2CppType.Of<MeshFilter>()))
            {
                var filter = found.TryCast<MeshFilter>();
                if (filter != null && filter.name == name && filter.sharedMesh != null &&
                    (name!="Stick" || filter.sharedMesh.name is "BranchABMesh" or "BranchABMeshLOD0") && filter.GetComponent<MeshRenderer>() != null)
                {
                    Models[name] = source = filter;
                    break;
                }
            }
        }
        if (source == null)
        {
            RLog.Warning($"[MoreThanLittleThings] Execution mesh missing: {name}.");
            return;
        }
        var model = new GameObject("Execution " + name);
        model.transform.SetParent(_prop, false);
        var mesh = source.sharedMesh;
        model.AddComponent<MeshFilter>().sharedMesh = mesh;
        model.AddComponent<MeshRenderer>().sharedMaterials = source.GetComponent<MeshRenderer>().sharedMaterials;
        var bounds = mesh.bounds;
        var scale = length / Mathf.Max(.001f, Vector3.Dot(bounds.size, axis));
        var rotation = Quaternion.FromToRotation(axis, _index == 8 ? Vector3.down : Vector3.up);
        model.transform.localRotation = rotation;
        model.transform.localScale = Vector3.one * scale;
        model.transform.localPosition = Vector3.up * (length * .5f - grip) - rotation * bounds.center * scale;
        if (_index==0) model.transform.localPosition += new Vector3(.009f,0,-.008f);
        if (_index == 8)
        {
            var wick = new GameObject("Wick").transform;
            wick.SetParent(_prop, false);
            wick.localPosition = Vector3.down * .159f;
            ForestBehaviours.PreviewFlame(wick);
        }
    }

    internal void Visible(bool visible)
    {
        if (_prop.gameObject.activeSelf!=visible) _prop.gameObject.SetActive(visible);
    }

    private float _slide;
    internal void Slide(float distance)
    {
        _slide=distance;
    }

    internal Vector3 EffigyContact(bool stake) => _prop.position+_prop.up*(stake ? -.445f : .59f);
    internal Vector3 ShaftPoint(Vector3 point) => _prop.position+_prop.up*Mathf.Clamp(Vector3.Dot(point-_prop.position,_prop.up),0,_length);

    internal void Move(Vector3 grip, Vector3 direction, Vector3 right)
    {
        var across = Vector3.ProjectOnPlane(right,direction);
        if (across.sqrMagnitude<.001f) across = Vector3.ProjectOnPlane(Vector3.up,direction);
        across.Normalize();
        _prop.SetPositionAndRotation(grip+direction*_slide,Quaternion.LookRotation(Vector3.Cross(across,direction),direction));
    }

    internal void Ignite(ExecutionRig victim,Transform? camera)
    {
        if (_index != 8 || _burn.Count != 0)
        {
            return;
        }
        _prop.gameObject.SetActive(false);
        void Attach(Transform joint, float size, Vector3 offset)
        {
            var flame = new GameObject("Execution flames").transform;
            _burn.Add(flame);
            flame.SetParent(joint, false);
            flame.localScale = Vector3.one / joint.lossyScale.x;
            flame.localPosition = offset / joint.lossyScale.x;
            ForestBehaviours.PreviewFlame(flame);
            foreach (var system in flame.GetComponentsInChildren<ParticleSystem>(true))
            {
                system.Stop(false,ParticleSystemStopBehavior.StopEmittingAndClear);
                system.gameObject.layer = 0;
                var main = system.main;
                main.scalingMode = ParticleSystemScalingMode.Hierarchy;
                main.simulationSpace = camera==joint ? ParticleSystemSimulationSpace.Local : ParticleSystemSimulationSpace.World;
                main.startLifetimeMultiplier = .32f;
                main.startSize = size;
                main.startSpeedMultiplier = .49f;
                var renderer = system.GetComponent<ParticleSystemRenderer>();
                if (renderer!=null) renderer.enabled = true;
                system.Play(false);
            }
        }
        Attach(victim.Torso,.32f,new Vector3(0,.12f,.17f));
        for (var side=-1;side<=1;side+=2)
        {
            Attach(victim.Wrist(side<0 ? 5 : 11),.23f,new Vector3(0,.05f,.065f));
            Attach(victim.Wrist(side<0 ? 6 : 12),.16f,Vector3.zero);
            if (camera!=null) Attach(camera,.098f,new Vector3(side*.221f,-.147f,.332f));
        }
    }

    internal void Extinguish()
    {
        foreach (var flame in _burn)
        {
            if (flame != null)
            {
                flame.gameObject.SetActive(false);
                Object.Destroy(flame.gameObject);
            }
        }
        _burn.Clear();
    }

    public void Dispose()
    {
        Extinguish();
        if (_knife != null) Object.Destroy(_knife);
        if (_clean != null) Object.Destroy(_clean);
        if (_stained != null) Object.Destroy(_stained);
        if (_steelMask != null) Object.Destroy(_steelMask);
        if (_bloodMask != null) Object.Destroy(_bloodMask);
        if (_material != null)
        {
            Object.Destroy(_material);
        }
    }
}

internal sealed class ExecutionWave : IDisposable
{
    private readonly GameObject _root = new("MTLT Shriek");
    private readonly VolumeProfile _profile = ScriptableObject.CreateInstance<VolumeProfile>();
    private readonly Volume _volume;
    private readonly LensDistortion _lens;

    internal ExecutionWave()
    {
        _volume = _root.AddComponent<Volume>();
        _volume.isGlobal = true;
        _volume.priority = 240f;
        _lens = _profile.Add(Il2CppType.Of<LensDistortion>(),false).Cast<LensDistortion>();
        var blur = _profile.Add(Il2CppType.Of<DepthOfField>(),false).Cast<DepthOfField>();
        blur.focusMode.Override(DepthOfFieldMode.Manual);
        blur.nearFocusStart.Override(.01f);
        blur.nearFocusEnd.Override(.045f);
        blur.farFocusStart.Override(.09f);
        blur.farFocusEnd.Override(.62f);
        _volume.sharedProfile = _profile;
    }

    internal void Pulse(float seconds)
    {
        var frame = seconds*48f - 74f;
        var wave = Mathf.Sin((frame+73f)*.29f);
        _lens.intensity.Override(.36f*wave);
        _volume.weight = (.73f+.2f*wave)*Mathf.SmoothStep(0,1,(frame+74)/9f)*Mathf.SmoothStep(1,0,(frame+28)/67f);
    }

    public void Dispose()
    {
        if (_root!=null) Object.Destroy(_root);
        if (_profile==null) return;
        foreach (var component in _profile.components) Object.Destroy(component);
        Object.Destroy(_profile);
    }
}
