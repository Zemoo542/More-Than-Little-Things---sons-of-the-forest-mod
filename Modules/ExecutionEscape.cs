using System;
using Bolt;
using RedLoader;
using TheForest.Utils;
using UnityEngine;
using UnityEngine.InputSystem;
using GameInput = Sons.Input.InputSystem;

namespace MoreThanLittleThings.Modules;

internal sealed partial class ExecutionPreview
{
    private const byte CounterCode=254;
    private const byte FailureCode=252;
    private const float RollStart=.56f, RollEnd=.74f;
    private Texture2D? _mouseRing,_mashStrip;
    private GUIStyle? _mashLabel;
    private float _uncover;

    private static float Saturate(float x) => System.Math.Clamp(x,0,1);

    private static Texture2D MouseRing()
    {
        const int size=132;
        var tex=new Texture2D(size,size*41,TextureFormat.RGBA32,false) {
            wrapMode=TextureWrapMode.Clamp, hideFlags=HideFlags.DontUnloadUnusedAsset
        };
        var pixels=new Color[size*size*41];
        for (var y=0;y<size;y++)
        for (var x=0;x<size;x++)
        {
            var dx=(x+.5f-size*.5f)/1.5f;
            var dy=(y+.5f-size*.5f)/1.5f;
            var radius=MathF.Sqrt(dx*dx+dy*dy);
            var angle=MathF.Atan2(dx,dy)/(2*MathF.PI);
            if (angle<0) angle+=1;
            var cap=MathF.Max(0,MathF.Abs(dy)-9);
            var shell=MathF.Sqrt(dx*dx+cap*cap);
            var pressed=dx<-.7f && dy>3;
            var line=dy>1 && MathF.Abs(dx)<1.4f || MathF.Abs(dy-2)<1.3f;
            var ink=shell<16 && (shell>=13 || pressed || line);
            for (var n=0;n<=40;n++)
            {
                var light=radius<32 ? (ink ? .028f : .99f) : radius>37 && angle<n/40f ? 1f : radius>37 ? .34f : .035f;
                var color=new Color(light,light,light,Saturate(41-radius));
                pixels[(n*size+y)*size+x]=color;
            }
        }
        tex.SetPixels(pixels);
        tex.Apply(false,true);
        return tex;
    }

    private static Texture2D MashStrip()
    {
        const int w=768,h=96;
        var texture=new Texture2D(w,h,TextureFormat.RGBA32,false) {
            wrapMode=TextureWrapMode.Clamp,hideFlags=HideFlags.DontUnloadUnusedAsset
        };
        var pixels=new Color[w*h];
        for (var y=0;y<h;y++)
        for (var x=0;x<w;x++)
        {
            var grain=((x*31+y*157+x*y*7)%101)/101f;
            var edge=MathF.Abs(y-48+.95f*MathF.Sin(x*.04f)+.7f*MathF.Sin(x*.19f));
            var fade=Saturate((42-edge+grain*4)/12)*Saturate((MathF.Min(x,w-x)-grain*12)/53);
            pixels[y*w+x]=new Color(.012f,.011f,.009f,fade*(.93f+.06f*grain));
        }
        texture.SetPixels(pixels);
        texture.Apply(false,true);
        return texture;
    }

    private Texture2D? _dial,_needle;

    private static Texture2D DrawDial(bool needle)
    {
        var width=needle ? 48 : 512;
        var height=needle ? 212 : 512;
        var texture=new Texture2D(width,height,TextureFormat.RGBA32,false) {
            wrapMode=TextureWrapMode.Clamp, hideFlags=HideFlags.DontUnloadUnusedAsset
        };
        var pixels=new Color[width*height];
        for (var y=0;y<height;y++)
        for (var x=0;x<width;x++)
        {
            var dx=x+.5f-width*.5f;
            var dy=y+.5f-height*.5f;
            if (needle)
            {
                var t=(y+.5f)/height;
                var line=MathF.Abs(dx)/(1+5*t);
                var light=Saturate(1.6f-line);
                var glow=.4f*MathF.Exp(-line*.91f);
                var ends=Mathf.SmoothStep(0,1,(t-.29f)*3.85f)*Saturate((1-t)*48);
                pixels[y*width+x]=new Color(1,.08f+.16f*light,.05f,(light+(1-light)*glow)*ends);
                continue;
            }
            var radius=MathF.Sqrt(dx*dx+dy*dy);
            var angle=MathF.Atan2(dx,dy)/(2*MathF.PI);
            if (angle<0) angle+=1;
            var arc=MathF.Min(angle-RollStart,RollEnd-angle);
            var lightRing=Saturate(2.85f-MathF.Abs(radius-212));
            var band=Saturate(12.8f-MathF.Abs(radius-212))*Saturate(arc*1250);
            var cap=Saturate(17.2f-MathF.Abs(radius-212))*Saturate(2.5f-MathF.Abs(arc)*1250);
            var bx=MathF.Max(0,MathF.Abs(dx)-85);
            var by=MathF.Max(0,MathF.Abs(dy)-32);
            var box=MathF.Sqrt(bx*bx+by*by);
            var outline=Saturate(3.3f-MathF.Abs(box-13));
            var alpha=MathF.Max(.23f*Saturate(217-radius),.74f*Saturate(16-box));
            alpha=MathF.Max(alpha,.7f*Saturate(6-MathF.Abs(radius-212)));
            var white=MathF.Max(cap,MathF.Max(lightRing*.9f,outline));
            var bg=(1-white)*(1-band);
            var edge=white*(1-band);
            pixels[y*width+x]=new Color(.016f*bg+edge+.67f*band,.022f*bg+edge+.98f*band,
                .03f*bg+edge+.78f*band,alpha*bg+edge+band);
        }
        texture.SetPixels(pixels);
        texture.Apply(false,true);
        return texture;
    }

    private void TimingDial(float value,string instruction)
    {
        _dial??=DrawDial(false);
        _needle??=DrawDial(true);
        var size=Mathf.Max(164,Screen.height*.232f);
        var center=new Vector2(Screen.width*.5f,Screen.height*(instruction is "TACKLE" or "PUNCH" ? .718f : .48f));
        GUI.color=Color.white;
        GUI.DrawTexture(new Rect(center.x-size*.5f,center.y-size*.5f,size,size),_dial);
        var saved=GUI.matrix;
        GUIUtility.RotateAroundPivot(360f*value,center);
        GUI.DrawTexture(new Rect(center.x-size*24/512,center.y-size*.494f,size*48/512,size*212/512),_needle);
        GUI.matrix=saved;
        _label??=new GUIStyle { alignment=TextAnchor.MiddleCenter,fontStyle=FontStyle.Bold };
        _label.normal.textColor=Color.white;
        _label.fontSize=Mathf.RoundToInt(size*.104f);
        GUI.Label(new Rect(center.x-size*.4f,center.y-size*.12f,size*.8f,size*.24f),"LMB",_label);
        _label.fontSize=Mathf.RoundToInt(size*.072f);
        var caption=new Rect(center.x-size*.54f,center.y+size*.49f,size*1.08f,size*.14f);
        GUI.color=new Color(.012f,.016f,.02f,.78f);
        GUI.DrawTexture(caption,Texture2D.whiteTexture);
        GUI.color=Color.white;
        GUI.Label(caption,instruction,_label);
    }

    private void DrawEscape(float value,bool timed,string instruction)
    {
        if (timed)
        {
            TimingDial(value,instruction);
            return;
        }
        _mouseRing??=MouseRing();
        _mashStrip??=MashStrip();
        var size=Mathf.Max(48,Screen.height*.062f);
        var x=Screen.width*.5f;
        var y=Screen.height*.709f;
        GUI.color=Color.white;
        GUI.DrawTexture(new Rect(x-4*size,y-size*.5f,8*size,size),_mashStrip);
        GUI.DrawTextureWithTexCoords(new Rect(x-3.35f*size,y-.54f*size,1.08f*size,1.08f*size),_mouseRing,
            new Rect(0,Mathf.RoundToInt(value*40)/41f,1,1/41f));
        _mashLabel??=new GUIStyle { alignment=TextAnchor.MiddleCenter,fontStyle=FontStyle.Normal };
        _mashLabel.normal.textColor=Color.white;
        _mashLabel.fontSize=Mathf.RoundToInt(size*.46f);
        GUI.Label(new Rect(x-2.37f*size,y-.51f*size,5.97f*size,size),"[Mash] Free Yourself",_mashLabel);
    }

    private sealed partial class Playback
    {
        private static readonly int[] DefenseFrame={10,72,2,14,45,43,0,94,22,58,64,150,65,23,85,4,25,43,29,61};
        private static readonly int[] DefenseSpan={11,18,17,7,13,18,0,17,23,14,34,15,12,59,17,12,12,13,15,7};
        private float _counterAt=float.PositiveInfinity;
        private float _progress,_effort;
        private float _failedAt=float.PositiveInfinity;
        private float _lastPress=float.NegativeInfinity;
        internal bool Failed => float.IsFinite(_failedAt);
        internal bool Miss(float now)
        {
            if (Failed || EscapeWindow<=0 || now<_start || Kicking || Countering) return false;
            _failedAt=Mathf.Min(now,HoldAt+EscapeWindow);
            if (Local) RLog.Msg($"[MoreThanLittleThings] Escape {Index+1} missed at {now-HoldAt:F2}s, progress {_progress:P0}.");
            ClosePrompt();
            return true;
        }

        private Vector3 _rollOffset;
        private float _moved;
        private bool _avoidedImpact;
        private InputAction? _primary;
        internal bool DefenseEnabled;
        internal bool Countering => float.IsFinite(_counterAt);
        internal float Blackout { get; private set; }
        internal float Progress => _progress;
        internal bool Prompt { get; private set; }
        private bool Dodge => Index is 2 or 13 or 15 or 18;
        internal bool Timed => Dodge || Index is 11 or 12;
        internal string Instruction => Index==11 ? "PUNCH" : Index==12 ? "TACKLE" : Index==2 ? "SIDESTEP" : Index==15 ? "DODGE" : "ROLL CLEAR";
        private float HoldAt => _start+ApproachSeconds[Index]+(DefenseFrame[Index]-1)/ActionRate[Index];
        private float Required => Index switch { 7 or 10 or 16 => 8, 0 or 5 or 14 or 17 or 19 => 12, 3 or 9 => 11, _ => 10 };
        private float EscapeWindow => !DefenseEnabled || Index==6 ? 0 : Timed ? (Index==13 ? DefenseSpan[Index]/ActionRate[Index] : 2.25f) : 3.55f+.085f*Required;
        private float ExtraTime => Mathf.Max(0,EscapeWindow-DefenseSpan[Index]/ActionRate[Index]);
        private float Phase(float now) => EscapeWindow>0 ? Mathf.Clamp01((now-HoldAt)/EscapeWindow) : 0;
        private float Delay(float now) => Phase(Mathf.Min(now,_failedAt))*ExtraTime;
        private float Strain => Window(Phase(Mathf.Min(Now,_failedAt)),0,.072f,.92f,1)*
            (Failed ? Mathf.SmoothStep(1,0,(Now-_failedAt)/.16f) : 1);
        private float PushBeat => Window(Now-_lastPress,0,.04f,.07f,.22f);
        private float Deadline => _start+Delay(float.PositiveInfinity)+ApproachSeconds[Index]+((Index switch {
            8 => 55, 9 => 82, 11 => 175, 16 => 183, _ => Hits[Index][^1]
        })-1)/ActionRate[Index];

        private void ClosePrompt()
        {
            if (_primary!=null && _primary.actionMap?.enabled!=false) _primary.Enable();
            _primary=null;
            Prompt=false;
            _progress=0;
        }

        internal bool TryEscape(float at)
        {
            if (Failed || _actor==null || EscapeWindow==0 || Kicking || Countering || at<HoldAt || at>=HoldAt+EscapeWindow) return false;
            if (Timed)
            {
                if (Phase(at)<RollStart || Phase(at)>RollEnd) return false;
                if (Dodge)
                {
                    _rollOffset=RollSpace();
                    if (_rollOffset.sqrMagnitude<.01f && !Live) _rollOffset=_facing*Vector3.right*1.2f;
                }
            }
            else if (at-HoldAt<1.12f) return false;
            if (Index==11) StartEliseFall();
            _counterAt=at;
            if (_lethal==this) _nextEscape=Time.time+600f;
            _counterElapsed=0;
            _rescuable=false;
            ClosePrompt();
            StopSounds();
            _wave?.Dispose();
            _wave=null;
            _prop?.Extinguish();
            _veil=0;
            Blackout=0;
            RLog.Msg($"[MoreThanLittleThings] Broke free of {Titles[Index]}.");
            return true;
        }

        internal bool Mash(float now)
        {
            if (Failed || EscapeWindow==0 || _actor==null || Kicking || Countering || now<_start ||
                now>=HoldAt+EscapeWindow || TheForest.DebugConsole.GetInstance()?._showConsole==true)
            {
                if (Prompt) ClosePrompt();
                return false;
            }
            var click=Mouse.current?.leftButton.wasPressedThisFrame==true;
            if (now<HoldAt)
            {
                if (click && Dodge) Miss(now);
                return false;
            }
            if (!Prompt)
            {
                Prompt=true;
                RLog.Msg($"[MoreThanLittleThings] Escape {Index+1} ready, {(Timed ? "timing" : $"{Required} clicks")}, window {EscapeWindow:F2}s.");
                var attack=GameInput.GetInputActionFromName(GameInput.Actions.PrimaryAction);
                if (attack!=null && attack.enabled)
                {
                    _primary=attack;
                    attack.Disable();
                }
            }
            if (Timed)
            {
                _progress=Phase(now);
                if (!click) return false;
                if (TryEscape(now)) return true;
                Miss(now);
                return false;
            }
            if (!float.IsFinite(_lastPress))
            {
                if (now-HoldAt>(Index==8 ? 1.42f : 1.12f))
                {
                    Miss(now);
                    return false;
                }
            }
            else if (_progress<1 && now-_lastPress>.30f)
            {
                _progress=Mathf.Max(0,_progress-Time.deltaTime*1.36f);
                if (_progress<=0)
                {
                    Miss(now);
                    return false;
                }
            }
            if (click)
            {
                _lastPress=now;
                _progress=Mathf.Min(1,_progress+1.0001f/Required);
            }
            _effort=Mathf.MoveTowards(_effort,_progress,Time.deltaTime*1.36f);
            return _progress>=1 && _effort>=.94f && TryEscape(now);
        }

        private Vector3 RollSpace()
        {
            var up=Vector3.up;
            for (var sign=1;sign>=-1;sign-=2)
            {
                var direction=_facing*Vector3.right*sign;
                var at=_origin+up*.65f;
                if (Physics.Raycast(at,direction,out _,2.12f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)) continue;
                if (Physics.Raycast(at+direction*1.75f,-up,out var hit,1.14f,Construction.Utils.Layers.GroundMask,QueryTriggerInteraction.Ignore)
                    && hit.normal.y>.73f && Mathf.Abs(hit.point.y-_origin.y)<.42f) return hit.point-_origin;
            }
            return Vector3.zero;
        }

        private void DodgeCrush(float t,Vector3 front,float rise)
        {
            var start=DefenseFrame[Index]+DefenseSpan[Index]*Phase(_counterAt);
            var f=Mathf.Min(132,start+t*ActionRate[Index]);
            _player.Apply(_victim,paired:true);
            _actor!.PoseCreature(f,Hits[Index],1,_player,Contact(1));
            _player.Restore();
            if (!_avoidedImpact && f>=87)
            {
                _avoidedImpact=true;
                _actor.Slam(_origin);
                Cue("event:/player/foley/body_fall_huge",_origin,.87f);
            }
            var roll=Mathf.SmoothStep(0,1,t/.41f);
            var sign=Vector3.Dot(_rollOffset,_facing*Vector3.right)<0 ? -1 : 1;
            var turn=Quaternion.AngleAxis(-360*roll*sign,front);
            var pivot=_victim[0];
            for (var i=0;i<Points;i++)
            {
                var spin=pivot+turn*(_victim[i]-pivot)+Vector3.up*(.17f*Mathf.Sin(Mathf.PI*roll));
                _escape[i]=Vector3.Lerp(spin,_escape[i],rise)+_rollOffset*roll;
            }
        }

        private readonly Vector3[] _recoverPose=new Vector3[Points];

        private void Stumble(float t,Vector3 front,Vector3 right)
        {
            var up=Vector3.up;
            var first=Mathf.SmoothStep(0,1,(t-.09f)/.32f);
            var second=Mathf.SmoothStep(0,1,(t-.38f)/.4f);
            var reel=Window(t,.03f,.33f,.37f,1.07f);
            var settle=Window(t,.29f,.51f,.59f,1.47f);
            var turn=Quaternion.AngleAxis(-32*reel+14*settle,up);
            var shift=front*(.21f*first+.16f*second)+right*(.15f*first-.08f*second);
            var hips=_attacker[0];
            var lower=up*(.115f*settle+.045f*reel);
            for (var j=0;j<Points;j++)
            {
                if (j is 10 or 16 or 19 or 21)
                {
                    var step=j is 10 or 19 ? first : second;
                    _recoverPose[j]+=step*(front*.37f+right*(j is 10 or 19 ? .17f : -.04f))+up*(.105f*Mathf.Sin(step*Mathf.PI));
                    continue;
                }
                if (j is 9 or 15)
                {
                    _recoverPose[j]+=shift*.52f-front*.09f*settle;
                    continue;
                }
                var weight=j is 0 or 8 or 14 ? .16f : j==1 ? .45f : 1f;
                _recoverPose[j]=hips+shift-lower+Quaternion.Slerp(Quaternion.identity,turn,weight)*(_recoverPose[j]-hips)
                    +weight*(front*(.095f*reel-.14f*settle)+right*(.089f*reel));
            }
            for (var h=7;h<=13;h+=6)
            {
                var sign=h==7 ? 1 : -1;
                var relax=Mathf.SmoothStep(0,1,(t-(h==7 ? .27f : .07f))/.64f);
                var shoulder=_recoverPose[h-2];
                var balance=Window(t,.19f,.45f,.52f,1.39f);
                var sway=.033f*Mathf.Sin((t+sign*.16f)*6);
                var wrist=shoulder+right*sign*(.105f+.31f*balance)-front*(.21f+sway)-up*(.61f-.29f*balance);
                var tip=h==7 ? 18 : 20;
                _recoverPose[h]=Vector3.Lerp(_recoverPose[h],wrist,relax);
                _recoverPose[h-1]=Vector3.Lerp(_recoverPose[h-1],shoulder+right*(.22f*sign)+front*.11f-up*.32f,relax);
                _recoverPose[tip]=Vector3.Lerp(_recoverPose[tip],wrist-up*.11f-front*.066f,relax);
            }
            _actor!.Hold(1-first,0);
            _actor.Ground(_recoverPose,_origin.y);
            _actor.Pose(_recoverPose,.26f+.43f*(1-first),7,_recoverPose[7],0);
            _actor.Watch(Vector3.Lerp(_player.Head.position,_origin+right*1.16f,Mathf.SmoothStep(0,1,(t-.32f)/.49f)),
                new Vector3(8*settle,0,6*reel),.62f,.21f*reel);
        }

        private void RedirectWeapon(float t,Vector3 front,Vector3 right)
        {
            var lift=Mathf.SmoothStep(0,1,t/.23f);
            var sign=Index is 1 or 3 or 9 ? -1 : 1;
            var shift=right*(sign*.36f*lift)+Vector3.up*(.13f*lift+.108f*Mathf.Sin(lift*Mathf.PI))+front*(.14f*lift);
            var release=Mathf.SmoothStep(0,1,(t-.23f)/.46f);
            var push=shift*(1-release);
            for (var i=0;i<Points;i++)
            {
                var reach=i is 7 or 13 or 18 or 20 ? 1f : i is 6 or 12 ? .63f : i is 2 or 3 or 4 or 5 or 11 or 17 ? .22f : 0;
                if (Index==8 && i is 12 or 13 or 20) reach*=.18f;
                _recoverPose[i]=_attacker[i]+push*reach;
                if (i is 7 or 13 or 18 or 20) _recoverPose[i]+=Vector3.down*(.26f*release);
            }
            if (Index==0) Stumble(t,front,right);
            else if (Index==8) BurnRecoil(t,front,right);
            else _actor!.Pose(_recoverPose,.72f*(1-release),7,_recoverPose[7],0);
            if (release>=1 && _prop==null) return;
            for (var hand=7;hand<=13;hand+=6)
            {
                if (Index==0 && hand==13) continue;
                _escape[hand]=Vector3.Lerp(_victim[hand]+shift,_escape[hand],release);
                _escape[hand-1]=Vector3.Lerp(_victim[hand-1]+shift*.52f,_escape[hand-1],release);
                var tip=hand==7 ? 18 : 20;
                _escape[tip]=Vector3.Lerp(_victim[tip]+shift,_escape[tip],release);
            }
            if (_prop==null) return;
            var axis=Quaternion.AngleAxis(sign*lift*18,front)*GuardAxis;
            var back=Index switch { 0 => .33f, 1 => -.16f, 3 => _prop.Reach-.19f, _ => 0f };
            var grip=_guardPoint;
            _prop.Move(grip+shift-axis*back,axis,Index==1 ? front : right);
            if (t>=.23f) Disarm(true);
        }

        private void MissedCharge(Clip clip,float t,Vector3 front)
        {
            var start=DefenseFrame[Index]+DefenseSpan[Index]*Phase(_counterAt);
            if (Index==2)
            {
                var run=Mathf.Clamp01(t/1.15f);
                var travel=3.9f*run*(1.66f-.66f*run);
                Sample(_recoverPose,clip.Enemy,Lead[Index]+start-1,clip.Frames,_origin+front*(.94f-travel),_facing*Quaternion.Euler(0,180,0));
                _actor!.Locomotion(_recoverPose,ApproachSeconds[Index]+t,1,_origin.y,false);
                _actor.Ground(_recoverPose,_origin.y);
                _actor.Pose(_recoverPose,.35f,4,_recoverPose[4],0);
                return;
            }
            _player.Apply(_victim,paired:true);
            var frame=Index==15 ? Mathf.Min(36,start+38*t) : Mathf.Min(43,start+16*t);
            _actor!.PoseCreature(frame,Hits[Index],0,_player,Contact(0),t);
            _player.Restore();
        }

        private bool Counter(Clip clip,float now,Vector3 gameEye,Quaternion gameView)
        {
            var t=Mathf.Max(0,now-_counterAt);
            var duration=Index switch { 12 => 2.46f, 13 => 2.13f, 15 => 4.60f, 14 => 1.97f, _ => 1.78f };
            if (Local && Live && Dodge && _moved<1 && _rollOffset.sqrMagnitude>.01f)
            {
                var step=Mathf.SmoothStep(0,1,t/(Index==13 ? .41f : .48f));
                LocalPlayer.SetPosition(LocalPlayer.Transform.position+_rollOffset*(step-_moved));
                _moved=step;
            }
            if (t>=duration)
            {
                ReleasePlayer();
                if (GroundRecovery(now)) return true;
                FinishClip();
                if (!_all || Index+1>=Enemies.Length) return false;
                Index++;
                _start=now+.65f;
                return true;
            }
            _actor!.Stage.position=_origin;
            if (Index==15 && t>=1.55f)
            {
                StunOnGround(t);
                return true;
            }
            var returnAt=Index==15 ? 1.55f : duration;
            var handoff=Mathf.SmoothStep(0,1,(t-returnAt+.54f)/.54f);
            var striking=Index is 4 or 7 or 10 or 11 or 12;
            var shove=Timed || striking || Index is 14 or 19 ? 0 : Window(t,0,.22f,.3f,.66f);
            var rise=Mathf.SmoothStep(0,1,Index==13 ? (t-.51f)/1.38f : (t-.34f)/1.23f);
            var front=_facing*Vector3.forward;
            var right=_facing*Vector3.right;
            var backward=Index==16 ? front : -front;
            var stand=Vector3.up*.15f*Mathf.Sin(rise*Mathf.PI);
            Sample(_escape,clip.Player,0,clip.Frames,_origin,_facing);
            if (Index==14) PeelFree(t,front,right);
            else for (var j=0;j<Points;j++)
            {
                var leg=j is 9 or 10 or 15 or 16 or 19 or 21;
                _escape[j]=Vector3.Lerp(_victim[j],_escape[j],rise)+(leg ? Vector3.zero : stand)+backward*(.24f*shove);
            }
            if (shove>0) for (var hand=7;hand<=13;hand+=6)
            {
                if (Index==0 && hand==13) continue;
                var side=hand==7 ? -1f : 1f;
                var target=_prop!=null ? Wrench(0)+right*(Index is 1 or 3 ? -.43f : .35f)+Vector3.up*.15f :
                    Index is 16 or 19 ? _victim[hand]+Vector3.up*.14f :
                    Vector3.Lerp(_actor!.Center,_actor.Face,.32f);
                var push=_escape[hand-2]+Vector3.ClampMagnitude(target+side*right*.16f-_escape[hand-2],.55f);
                var shift=(push-_escape[hand])*shove;
                _escape[hand]+=shift;
                _escape[hand-1]+=shift*.5f;
                _escape[hand==7 ? 18 : 20]+=shift;
            }
            if (Index==0)
            {
                var dip=Window(t,0,.21f,.24f,.78f);
                for (var j=0;j<Points;j++)
                {
                    if (j is 9 or 10 or 15 or 16 or 19 or 21) continue;
                    _escape[j]-=(right*.18f+Vector3.up*.14f)*dip*(j is 0 or 8 or 14 ? .5f : 1);
                }
            }
            if (Index==13) DodgeCrush(t,front,rise);
            else if (Dodge)
            {
                var step=Mathf.SmoothStep(0,1,t/.48f);
                var lean=Quaternion.AngleAxis((Index==18 ? -360*step : -32*Mathf.Sin(step*Mathf.PI))*Mathf.Sign(Vector3.Dot(right,_rollOffset)),front);
                var pivot=_escape[0];
                for (var j=0;j<Points;j++) _escape[j]=pivot+lean*(_escape[j]-pivot)+_rollOffset*step;
            }
            else if (Index is 16 or 17 or 19)
            {
                for (var foot=10;foot<=16;foot+=6)
                {
                    var kick=Window(t,foot==10 ? 0 : .08f,.23f,.32f,.58f);
                    var move=Index==19
                        ? (Vector3.up*.205f+front*(foot==10 ? -.246f : .33f)+right*(foot==10 ? -.16f : .14f))*kick
                        : (Vector3.up*.38f+front*.27f)*kick;
                    _escape[foot]+=move;
                    _escape[foot-1]+=move*.62f;
                    _escape[foot==10 ? 19 : 21]+=move;
                }
            }
            if (Index==12) Tackle(t,front,right);
            else if (striking) FightBack(t,front,right);
            if (Index is 0 or 1 or 3 or 8 or 9) RedirectWeapon(t,front,right);
            if (Dodge && Index!=13) MissedCharge(clip,t,front);
            _player.Ground(_escape,_origin.y+_rollOffset.y*rise);
            _player.Apply(_escape,paired:true);
            if (Index is 10 or 11) _player.Fist(_facing,Window(t,.025f,.155f,.36f,.68f));
            if (Index is 14 or 19)
            {
                var frame=DefenseFrame[Index]+DefenseSpan[Index]*Phase(_counterAt);
                _actor.PoseCreature(frame,Hits[Index],1,_player,Contact(1),t);
                if (Index==14 && _counterElapsed<.93f && t>=.93f)
                    GameTools.PlayEvent(GameTools.ResolveEvent("creepyHitsFlesh","CreepyHits"),_origin,.32f);
            }
            else if (Index==17)
            {
                var frame=DefenseFrame[Index]+DefenseSpan[Index]*Phase(_counterAt);
                _actor.PoseCreature(frame,Hits[Index],1,_player,Contact(1),t);
                if (Live && Enemy!=null && BoltNetwork.isServerOrNotRunning && t>=.16f && _moved<1)
                {
                    var step=Mathf.SmoothStep(0,1,(t-.16f)/.55f);
                    var at=Enemy.transform.position+Vector3.up*.7f;
                    var distance=(step-_moved)*1.65f;
                    var mask=Construction.Utils.Layers.GroundMask;
                    if (!Physics.Raycast(at,front,out _,distance+.6f,mask,QueryTriggerInteraction.Ignore) &&
                        Physics.Raycast(at+front*distance,Vector3.down,out var ground,1.1f,mask,QueryTriggerInteraction.Ignore) &&
                        ground.normal.y>.74f && Mathf.Abs(ground.point.y-Enemy.transform.position.y)<.34f)
                        Enemy.SetPositionAndRotation(ground.point,Enemy.transform.rotation);
                    _moved=step;
                }
            }
            else if (!Timed && Index is not (0 or 8) && !striking)
            {
                var retreat=Index is 1 or 3 or 9 ? Mathf.Max(0,t-.21f) : t;
                _actor!.BreakAway(front,right,retreat,Index is 11 or 12 or 10,Index==8);
            }
            _counterElapsed=t;
            if (t>=.94f || handoff>0) RejoinEnemy(handoff);
            _player.BlendPose(1-handoff);
            _actor!.UpdateBlood();
            if (Local)
            {
                _camera=LocalPlayer.MainCamTr;
                if (Index==8)
                {
                    gameEye=_camera.position;
                    gameView=_camera.rotation;
                }
                _camPos=_camera.localPosition;
                _camRot=_camera.localRotation;
                if (_third)
                {
                    var target=Vector3.Lerp(_actor.Center,_player.Chest,.6f);
                    _camera.position=Vector3.Lerp(_eye,target+right*(Index==12 ? -3.4f : 3.4f)+Vector3.up*1.14f,Mathf.SmoothStep(0,1,t/.55f));
                    _camera.rotation=Quaternion.LookRotation(target-_camera.position);
                }
                else
                {
                    var baseView=gameView;
                    var pos=_player.Head.position+Vector3.up*.12f+front*.12f;
                    if (Index==12)
                    {
                        var dive=Window(t,.05f,.33f,1.21f,1.65f);
                        pos-=right*(.205f*dive)+front*(.18f*dive);
                        pos.y=Mathf.Max(_origin.y+.61f,pos.y);
                    }
                    if (Dodge) pos.y=Mathf.Max(pos.y,_origin.y+.24f);
                    var focus=_prop!=null ? _prop.Tip : _actor.Face;
                    if (Index==8) focus=Vector3.Lerp(_actor.Center,_actor.Face,.71f);
                    if (Index==0)
                    {
                        focus=Vector3.Lerp(_recoverPose[7],_actor.Face,Mathf.SmoothStep(0,1,(t-.16f)/.24f));
                        if (_prop==null) focus=Vector3.Lerp(focus,_clubLanding,.82f*Window(t,.43f,.82f,.94f,1.37f));
                    }
                    if (Index==14) focus=Vector3.Lerp(focus,_origin+front*.95f,Window(t,.12f,.48f,.78f,1.17f));
                    if (Index==12) focus=Vector3.Lerp(_actor.Face,_actor.Center,.64f*Window(t,.04f,.32f,.57f,1.28f));
                    else if (striking) focus=Vector3.Lerp(focus,_player.Point(13),.29f*Window(t,.05f,.18f,.3f,.61f));
                    var look=Index is 7 or 11 or 12 ? ForwardView(focus-pos) : Quaternion.LookRotation(focus-pos);
                    if (Index==11 && t>.28f)
                    {
                        var follow=Window(t,.28f,.67f,.93f,1.39f);
                        var sideView=Quaternion.LookRotation(Vector3.Lerp(_actor.Center,_actor.Face,.32f)-pos);
                        look=Quaternion.Slerp(look,sideView,follow);
                    }
                    _camera.position=Vector3.Lerp(_eye,pos,Mathf.SmoothStep(0,1,t/.29f));
                    _camera.rotation=Quaternion.Slerp(_view,look,Mathf.SmoothStep(0,1,t/.44f));
                    var returnView=Index switch
                    {
                        11 => Mathf.SmoothStep(0,1,(t-.94f)/.63f),
                        12 => Mathf.SmoothStep(0,1,(t-1.36f)/.81f),
                        _ => rise
                    };
                    _camera.rotation=Quaternion.Slerp(_camera.rotation,baseView,returnView);
                    if (Index==12) _camera.rotation*=Quaternion.Euler(7*Window(t,.75f,.82f,.84f,1.04f),0,-9*Window(t,.33f,.69f,.83f,1.2f));
                    else if (striking) _camera.rotation*=Quaternion.Euler(-4*Window(t,.21f,.29f,.31f,.49f),0,5*Window(t,.12f,.28f,.31f,.56f));
                    if (Index==14) _camera.rotation*=Quaternion.Euler(8*Window(t,.885f,.97f,.99f,1.19f),0,0);
                    if (Index==13)
                        _camera.rotation*=Quaternion.Euler(0,0,-56f*Window(t,0,.17f,.23f,.49f)*Mathf.Sign(Vector3.Dot(right,_rollOffset)));
                }
                _camera.position=Vector3.Lerp(_camera.position,gameEye,handoff);
                _camera.rotation=Quaternion.Slerp(_camera.rotation,gameView,handoff);
                Blackout=(_third ? .82f : .23f)*Mathf.Sin(handoff*Mathf.PI);
            }
            return true;
        }
    }
}
