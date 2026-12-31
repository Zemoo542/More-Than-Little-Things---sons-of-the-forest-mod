using UnityEngine;

namespace MoreThanLittleThings.Modules;

internal sealed partial class ExecutionPreview
{
    private sealed partial class Playback
    {
        private static readonly int[] Lead = { 94, 81, 73, 84, 80, 116, 91, 82, 99, 88, 69, 79, 60, 68, 62, 64, 65, 57, 69, 76 };
        private static readonly float[] ApproachSeconds = { 1.68f, 1.41f, .91f, 1.19f, 1.83f, 2.63f, 1.29f, 1.14f, 1.95f, 1.48f, 1.18f, 1.87f, 1f, 1.43f, 1.56f, 1.37f, 1.33f, 1.22f, 1.61f, 1.86f };
        private static readonly float[] ActionRate = { 37, 36, 40, 37, 36, 34, 47, 38, 37, 36, 33, 37, 60, 35, 36, 38, 35, 37, 35, 38 };
        private ExecutionEffects? _prop;
        private bool _cried;
        private bool _ringing;
        private float _veil;

        private static float Window(float t, float a, float b, float c, float d) =>
            Mathf.SmoothStep(0, 1, (t - a) / (b - a)) * Mathf.SmoothStep(1, 0, (t - c) / (d - c));

        private Vector3 Position(float x,float y,float z) => _origin + _facing*new Vector3(x,y,z);

        private float Contest(float frame) => Index is 0 or 1 or 3 or 8 or 9 ? Strain : 0;

        private Vector3 _guardPoint;
        private Vector3 BlockPoint => _victim[4]+_facing*new Vector3(0,-.07f+.075f*_effort,.34f+.09f*_effort);

        private Vector3 Wrench(float frame)
        {
            var t=Now-HoldAt;
            var shake=.012f*Mathf.Sin(t*29)+.008f*Mathf.Sin(t*17);
            var push=.08f*(1-Phase(Now))+.21f*_effort+shake;
            var twist=.046f*Mathf.Sin(t*4.6f)+.018f*Mathf.Sin(t*9.8f);
            var anchor=Index is 1 or 3 or 9 ? _victim[2] : _victim[4];
            return anchor+_facing*(Index switch {
                0 => new Vector3(-.12f+twist,.04f+push*.55f,.26f+push*.23f),
                1 => new Vector3(-.04f+twist,.34f+push,.07f),
                3 => new Vector3(.025f+twist+push*.28f,.14f+shake,.27f+push*.35f),
                8 => new Vector3(.125f+twist+push*.26f,.01f+shake,.23f+push),
                _ => new Vector3(-.045f+twist,.325f+push,.049f)
            });
        }

        private Vector3 GuardAxis => (_facing*(Index switch {
            0 => new Vector3(-1,.21f,.13f),
            1 => new Vector3(.12f,1,.05f),
            3 => new Vector3(.19f+.18f*_effort,.02f,-1),
            8 => new Vector3(.26f,-1,.11f),
            _ => new Vector3(-.08f,-1,.15f)
        })).normalized;

        private float Drive(float seconds)
        {
            var t=Mathf.Repeat(seconds,1.32f);
            var haul=Window(t,0,.27f,.31f,.52f);
            var snap=Window(t,.32f,.49f,.56f,.84f);
            var catchUp=Window(t,.71f,.86f,.92f,1.29f);
            return -.72f*haul+snap-.38f*catchUp+.32f*PushBeat;
        }

        private void Struggle()
        {
            var amount=Strain;
            if (Index==12) { Kneel(amount); return; }
            if (amount<=0 || Timed) return;
            var clock=Now-HoldAt;
            var effort=(.07f*_effort+.02f*PushBeat+.024f*Mathf.Sin(clock*6.8f))*amount;
            var sway=Mathf.Sin(clock*4.62f);
            var pressure=Drive(clock)*amount;
            var pivot=Index switch {
                14 => (_victim[5]+_victim[11])*.5f,
                19 or 16 => (_victim[10]+_victim[16])*.5f,
                _ => _victim[0]
            };
            var hip=_attacker[0];
            var side=_facing*Vector3.right;
            var forward=_facing*Vector3.forward;
            for (var j=0;j<Points;j++)
            {
                var leg=j is 8 or 9 or 10 or 14 or 15 or 16 or 19 or 21;
                var offset=j is 0 or 1 ? 0 : j is 2 or 5 or 11 ? .065f : .117f;
                var lean=Mathf.Sin((clock-offset)*4.62f);
                var load=Drive(clock-offset)*amount;
                if (Index==14)
                {
                    var swing=Quaternion.AngleAxis(13*load,side)*Quaternion.AngleAxis(-12*pressure,forward);
                    _victim[j]=pivot+swing*(_victim[j]-pivot)+Vector3.up*(.155f*pressure)-forward*(.108f*pressure);
                    if (j is 9 or 10 or 15 or 16 or 19 or 21)
                    {
                        var kick=amount*Window(Mathf.Repeat(clock+(j is 9 or 10 or 19 ? 0 : .66f),1.32f),0,.24f,.32f,.64f);
                        _victim[j]+=Vector3.up*(.245f*kick)+forward*((j is 9 or 15 ? .13f : .31f)*kick);
                    }
                }
                else if (Index is 16 or 19)
                {
                    var pull=Quaternion.AngleAxis(8*pressure,Vector3.up);
                    var arc=pull*(_victim[j]-pivot);
                    _victim[j]=pivot+arc+forward*(.127f*pressure)+Vector3.up*(leg ? .06f*pressure : .136f*Mathf.Max(0,load));
                    _victim[j].y=Mathf.Max(_origin.y+.075f,_victim[j].y);
                }
                else if (!leg && j!=0)
                {
                    var heave=Quaternion.AngleAxis(9*load,forward)*Quaternion.AngleAxis(8*load,Vector3.up);
                    _victim[j]=pivot+heave*(_victim[j]-pivot)+Vector3.up*(.079f*Mathf.Max(0,load));
                    if (Index<13 && Index!=5)
                    {
                        var turn=Quaternion.AngleAxis(8*load,side)*Quaternion.AngleAxis(-9*pressure,Vector3.up);
                        _attacker[j]=hip+turn*(_attacker[j]-hip)+forward*(.055f*load);
                    }
                }
                if (!leg)
                {
                    var weight=j==0 ? .26f : j==1 ? .62f : 1;
                    _victim[j]+=weight*(side*(lean*.044f*amount)+Vector3.up*effort);
                    if (Index<13 && Index!=5)
                        _attacker[j]+=weight*(side*(lean*.053f*amount)+forward*effort*1.5f-Vector3.up*(sway*.037f*amount));
                }
                else if (Index is 16 or 19 && j is 9 or 15)
                {
                    var sign=j is 8 or 9 or 10 or 19 ? -1 : 1;
                    _victim[j]+=amount*(Vector3.up*(.08f+.077f*sign*sway)-forward*(.095f*sign*lean));
                }
            }
        }

        private void Resist(float frame, float cry)
        {
            if (Index==12) return;
            if (Index == 8) _veil = Window(frame,55,59,124,137)*.15f;
            if (Index == 5) _victim[17] += _facing*Vector3.right*(.023f*cry*Mathf.Sin(frame*1.71f));
            for (var hand = 7; hand <= 13; hand += 6)
            {
                var s = hand == 7 ? -1f : 1f;
                var t = frame + s*1.5f;
                var head = _victim[4];
                var chest = _victim[2];
                Vector3 Local(float x,float y,float z) => _facing*new Vector3(s*x,y,z);
                var (anchor, amount) = Index switch
                {
                    0 => (head+Local(.17f,.09f,.22f),Window(t,80,90,97,103)),
                    1 => (Position(-.06f+s*.047f,.405f+s*.065f,-.603f),Window(t,103,111,161,183)),
                    2 => (_victim[0]+Local(.18f,.035f,.25f),Window(t,27,40,71,88)),
                    3 => (chest+Local(.069f,.03f-s*.063f,.23f+s*.09f),Window(t,24,35,87,97)),
                    4 when hand==13 => (chest+Local(.28f,.13f,.33f),Window(t,5,15,22,35)),
                    4 => (head+Local(.135f,.13f,.17f),Window(t,45,58,68,77)),
                    5 => (head+Local(.171f,.04f+s*.03f,.088f),Window(t,-102,-77,-31,-6)),
                    6 => (head+Local(.17f,.22f,.19f),Window(t,74,91,101,108)),
                    7 => (head+Local(.16f,.067f,.21f+s*.045f),Window(t,5,15,50,70)),
                    8 => (head+Local(.19f,.015f+.13f*Mathf.Sin(frame*.37f+s*2),.167f),Window(t,58,63,117,131)),
                    9 => (Vector3.Lerp(chest+Local(.16f,.35f,.04f),chest+Local(.076f,.135f,.052f),Mathf.SmoothStep(0,1,(t-111)/11)),Window(t,57,69,224,250)),
                    10 => (head+Local(.144f,.21f+.045f*Mathf.Sin(t*.43f),.14f),Window(t,26,36,136,157)),
                    11 => (head+Local(.17f,.17f,.16f),Window(t,48,61,73,82)+Window(t,120,132,156,171)+.74f*Window(t,173,181,204,220)),
                    13 => (chest+Local(.19f,.37f,-.15f),Window(t,53,72,83,91)),
                    14 => (chest+Local(.22f,.18f+.075f*Mathf.Sin(t*.39f),.29f),Window(t,24,35,112,127)),
                    15 => (head+Local(.153f,.21f+.07f*Mathf.Cos(t*.22f),.09f),Window(t,57,76,132,150)),
                    16 => (_victim[hand],Window(t,55,78,207,235)),
                    17 => (chest+Local(.39f,.009f+.07f*Strain,.04f),Window(t,26,42,120,133)),
                    18 => (chest+Local(.23f,.31f+.06f*Mathf.Sin(t*.31f+s),.11f),Window(t,42,53,98,112)),
                    19 => (head+Local(.19f,.2f,.12f),Window(t,47,57,66,78)),
                    _ => (chest,0f)
                };
                if (Index == 10 && hand == 13)
                {
                    var counter = Window(frame,54,62,63,71)+Window(frame,90,97,98,109);
                    anchor = Vector3.Lerp(anchor,_attacker[4]+Local(.03f,.025f,-.147f),counter);
                }
                if (Index==11 && Strain>0)
                {
                    var guard=hand==13 ? head+Local(.205f,.103f,.086f) : chest+Local(.147f,.207f,.083f);
                    anchor=Vector3.Lerp(anchor,guard,Strain);
                    amount=Mathf.Max(amount,Strain);
                }
                var contest=Contest(frame);
                if (Index==5 && Strain>0)
                {
                    anchor=Vector3.Lerp(anchor,BlockPoint+Local(.165f,-.037f,-.044f),Strain);
                    amount=Mathf.Max(amount,Strain);
                }
                if (Index==0 && hand==13 && contest>0)
                {
                    anchor=Vector3.Lerp(anchor,chest+Local(.16f,-.08f,.12f),contest);
                    amount=contest;
                }
                else if (contest>0)
                {
                    var grip=Wrench(frame)+Local(.067f,-.016f,-.018f)+GuardAxis*(s*.042f);
                    if (Index==0) grip=Wrench(frame)+Local(.025f,-.047f,-.067f);
                    if (Index is 1 or 3)
                    {
                        var outward=Vector3.ProjectOnPlane(Local(1,0,0),GuardAxis).normalized;
                        var around=Vector3.Cross(outward,GuardAxis)*s;
                        grip=Wrench(frame)+GuardAxis*(s*.085f)+outward*.046f-around*.084f;
                    }
                    anchor=Vector3.Lerp(anchor,grip,contest);
                    amount=Mathf.Max(amount,contest);
                }
                if (hand==7) _player.LeftHold = amount;
                else _player.RightHold = amount;
                var delta = (anchor-_victim[hand])*amount;
                _victim[hand] += delta;
                _victim[hand-1] += delta*.45f;
                var tip=hand==7 ? 18 : 20;
                _victim[tip]+=delta;
            }
        }

        private void Hand(int hand, Vector3 wrist, Vector3 direction, float amount)
        {
            var shift = (wrist-_attacker[hand])*amount;
            _attacker[hand-1] += shift*.43f;
            _attacker[hand] += shift;
            var tip = hand==7 ? 18 : 20;
            _attacker[tip] = Vector3.Lerp(_attacker[tip]+shift,_attacker[hand]+direction*.145f,amount);
        }

        private void GroundAttack(float frame,int[] hits)
        {
            var pose=Window(frame,126,145,230,244);
            var right=_facing*Vector3.right;
            var front=_facing*Vector3.forward;
            var up=Vector3.up;
            var best=0f;
            var joint=2;
            var point=Contact(2);
            var actor=_actor!;
            var leftDrive=0f;
            var rightDrive=0f;
            var leftTip=Vector3.zero;
            var rightTip=Vector3.zero;
            for (var h=7;h<=13;h+=6)
            {
                var side=h==7 ? 1f : -1f;
                var shoulder=_attacker[h-2];
                var brace=_player.Chest+side*right*.32f+up*.14f+front*.038f;
                var guard=shoulder+side*right*.094f-front*.236f-up*.105f;
                var pin=Window(frame,126,144,156,169);
                var wrist=Vector3.Lerp(guard,brace,pin);
                var direction=Vector3.Slerp((-front-up*.63f).normalized,Vector3.down,pin);
                var tipOffset=ExecutionActor.Claw(h).magnitude*Mathf.Abs(actor.Wrist(h).lossyScale.x);
                for (var i=3;i<hits.Length;i++)
                {
                    var both=i==hits.Length-1;
                    if (!both && (i%2==1 ? 13 : 7)!=h) continue;
                    var dt=frame-hits[i];
                    var load=Window(dt,both ? -15 : -12,-6,-5,0);
                    var retract=Window(dt,1,5,6,both ? 15 : 10);
                    var drive=Window(dt,-6,0,1.5f,both ? 10 : 7);
                    if (drive+load+retract<=0) continue;
                    var target=Contact(i)+side*right*(both ? .082f : 0);
                    var axis=(target-shoulder).normalized;
                    axis=(axis+Vector3.down*1.3f).normalized;
                    var raised=shoulder+right*side*.116f+up*.205f-front*.205f;
                    var wind=Vector3.Lerp(wrist,raised,load);
                    var recoil=target-axis*(tipOffset+.18f)+right*side*.078f;
                    wind=Vector3.Lerp(wind,recoil,retract);
                    var end=target-axis*(tipOffset-.032f);
                    var arc=4*drive*(1-drive);
                    wrist=Vector3.Lerp(wind,end,drive)+arc*(up*.054f+right*side*.024f);
                    direction=Vector3.Slerp(direction,axis,Mathf.Max(drive,Mathf.Max(load*.88f,retract*.76f)));
                    if (h==7) { leftDrive=drive; leftTip=target; }
                    else { rightDrive=drive; rightTip=target; }
                    if (drive>best)
                    {
                        best=drive;
                        joint=both ? 2 : h;
                        point=target;
                    }
                }
                if (h==13 && Strain>0)
                {
                    var raised=shoulder-right*.227f+up*.186f-front*.123f;
                    wrist=Vector3.Lerp(wrist,raised,Strain);
                    direction=Vector3.Slerp(direction,(-up-right*.44f).normalized,Strain);
                    rightDrive*=1-Strain;
                    if (joint==13) best*=1-Strain;
                }
                Hand(h,wrist,direction,pose);
                var elbow=shoulder+right*side*.215f+front*.06f+up*.075f;
                _attacker[h-1]=Vector3.Lerp(_attacker[h-1],elbow,pose);
            }
            actor.Hold(pose,pose);
            actor.Pose(_attacker,.48f,joint,point,best);
            actor.ClawContact(joint,leftTip,rightTip,leftDrive,rightDrive);
        }

        private void Grapple(float frame)
        {
            if (_prop != null || Index==12) return;
            if (Index==7 && frame is >83 and <118)
            {
                var front=_facing*Vector3.forward;
                var right=_facing*Vector3.right;
                var center=(_player.Point(5)+_player.Point(11))*.5f;
                var pivot=_attacker[14];
                var offset=center+front*.753f-right*.128f-Vector3.up*.202f-pivot;
                var brace=Window(frame,83,94,111,118);
                for (var j=0;j<Points;j++)
                {
                    if (j is 10 or 19) continue;
                    _attacker[j]+=offset*(brace*(j==9 ? .47f : 1));
                }
            }
            float left = 0;
            for (var hand=7; hand<=13; hand+=6)
            {
                var side = hand==7 ? 1f : -1f;
                var t = frame + side*1.25f;
                var shoulder = _player.Point(side>0 ? 11 : 5)+_facing*new Vector3(side*.036f,.022f,.081f);
                var throat = _player.Point(3) + _facing*new Vector3(side*.085f,.097f,.06f);
                throat+=_facing*new Vector3(.012f*side,.014f,-.012f)*(Window(t,56,64,68,78)+Window(t,91,100,105,114));
                var (anchor,amount) = Index switch
                {
                    2 => (_victim[0]+_facing*new Vector3(side*.19f,.007f,.13f),Window(t,25,37,67,77)),
                    4 when hand==7 => (_player.Point(13),Window(t,6,17,29,41)),
                    7 => (shoulder+_facing*Vector3.right*(.045f*side),Window(t,75,87,117,124)),
                    10 => (throat,Window(t,22,33,161,181)),
                    11 when hand==7 => (Position(.69f,.095f,.41f),Window(t,31,42,78,95)),
                    _ => (Vector3.zero,0f)
                };
                if (hand==7) left=amount;
                else _actor!.Hold(left,amount);
                Hand(hand,anchor,(_player.Chest-anchor).normalized,amount);
            }
        }

        private void Weapon(float f)
        {
            var actor = _actor!;
            var prop = _prop!;
            var forward = _facing*Vector3.forward;
            var right = _facing*Vector3.right;
            var up = Vector3.up;
            var primary = Index is 0 or 8 or 9 ? 7 : 13;
            var secondary = 20-primary;
            var shoulder = _attacker[primary-2];
            var grip = shoulder + right*.15f - up*.39f - forward*.23f;
            var shaft = (right*.36f-up*.65f-forward*.64f).normalized;
            var weight = 0f;
            var assist = 1f;
            var spacing = .19f;
            var release = 0f;
            if (Index==0)
            {
                var carry = Mathf.SmoothStep(1,0,(f+15)/24);
                var wind = Window(f,-9,12,15,24);
                var swing = Window(f,15,24,24.5f,34);
                var follow = Window(f,24,34,36,51);
                var center = Window(f,37,52,112,137);
                var lift = Window(f,68,86,90,99);
                var blow = Window(f,89,98,100,114);
                var stride = Mathf.Sin((f-3)*.091f);
                var turn = Mathf.SmoothStep(0,1,(f-14)/21);
                var sweep = Mathf.Lerp(1.68f,-1.60f,turn);
                grip = Vector3.Lerp(grip,shoulder+right*.22f-up*(.47f+.023f*stride)-forward*(.215f+.073f*stride),carry);
                shaft = Vector3.Slerp(shaft,(right*.22f-forward*.56f+up*(.79f+stride*.08f)).normalized,carry);
                shaft = Vector3.Slerp(shaft,(right+up*.65f+forward*.17f).normalized,wind);
                var arc = (right*Mathf.Sin(sweep)-forward*Mathf.Cos(sweep)+up*(.43f-turn*.98f)).normalized;
                shaft = Vector3.Slerp(shaft,arc,Window(f,10,16,36,49));
                shaft = Vector3.Slerp(shaft,(-right-forward*.46f-up*.38f).normalized,follow);
                shaft = Vector3.Slerp(shaft,up-forward*.42f,center);
                shaft = Vector3.Slerp(shaft,up+forward*.79f,lift);
                shaft = Vector3.Slerp(shaft,-forward-up*.245f,blow).normalized;
                grip += (right*.18f+up*.55f+forward*.28f)*wind;
                grip = Vector3.Lerp(grip,_attacker[2]-right*.26f-forward*.43f,follow);
                var middle = _attacker[2]+up*(.17f+lift*.58f)-forward*(.36f-lift*.12f)+right*.04f;
                middle -= right*(.115f*Window(f,35,47,53,67));
                grip = Vector3.Lerp(grip,middle,center);
                grip = Vector3.Lerp(grip,Contact(0)-shaft*prop.Reach,swing);
                grip = Vector3.Lerp(grip,Contact(1)-shaft*prop.Reach,blow);
                assist = center;
                spacing = .132f;
                weight = Mathf.Max(swing,blow);
            }
            else if (Index==1)
            {
                var draw=Window(f,-12,12,16,25);
                var drive=Window(f,17,25.8f,26.4f,34);
                var follow=Window(f,25,34,37,54);
                var hands=Mathf.SmoothStep(0,1,(f-43)/20);
                var stake=Mathf.SmoothStep(0,1,(f-36)/28);
                var raise=Window(f,63,89,95,103);
                var plunge=Mathf.SmoothStep(0,1,(f-95)/8);
                var coil=Window(f,-13,9,12,24);
                var unwind=Window(f,14,28,32,53);
                var load=Window(f,15,21,24,35);
                var tilt=Window(f,93,104,106,118);
                var hips=_attacker[0];
                for (var j=0;j<Points;j++)
                {
                    if (j is 9 or 10 or 15 or 16 or 19 or 21) continue;
                    var lower=j is 0 or 8 or 14;
                    var twist=(lower ? .38f : 1)*(19*coil-22*unwind);
                    var strideOffset=right*(.072f*coil-.058f*unwind)+forward*(.115f*load+.102f*Window(f,20,26,27,39));
                    strideOffset-=up*(.063f*coil+.095f*tilt);
                    var lean=lower ? 0 : j==1 ? .44f : 1;
                    _attacker[j]=hips+Quaternion.AngleAxis(twist,up)*(_attacker[j]-hips)+strideOffset-forward*(lean*.082f*tilt);
                }
                var swing=Mathf.SmoothStep(0,1,(f-16)/23);
                var azimuth=1.79f-3.43f*swing;
                var pitch=.63f-1.14f*Mathf.SmoothStep(0,1,(f-15)/16);
                var arc=(right*Mathf.Sin(azimuth)-forward*Mathf.Cos(azimuth)+up*pitch).normalized;
                shaft=Vector3.Slerp((right*.57f+up*.78f-forward*.38f).normalized,arc,Mathf.SmoothStep(0,1,(f+12)/25));
                shaft=Vector3.Slerp(shaft,up,stake).normalized;
                grip=_attacker[2]-forward*.35f+up*.16f-right*.128f;
                grip=Vector3.Lerp(grip,_attacker[2]+right*.236f+up*.35f-forward*.19f,draw);
                grip=Vector3.Lerp(grip,_attacker[2]-right*.45f-forward*.26f-up*.098f,follow);
                var lowGrip=.316f*(1-hands);
                prop.Slide(lowGrip);
                var pass=_attacker[2]-right*.348f+up*.419f-forward*.139f;
                var touch=Contact(0)-shaft*(.59f+lowGrip);
                var end=Vector3.Lerp(pass,touch,Window(f,23.5f,26,26.1f,28.5f));
                grip=Vector3.Lerp(grip,end,drive);
                grip+=up*(.065f*Mathf.Sin(drive*Mathf.PI)-.078f*Window(f,49,60,65,74));
                grip=Vector3.Lerp(grip,Position(-.06f,1.39f,-.51f)+right*(.067f*(1-plunge)),raise);
                grip=Vector3.Lerp(grip,Position(-.06f,.685f,-.51f),plunge);
                release=Mathf.SmoothStep(0,1,(f-119)/15);
                spacing=Mathf.Lerp(.19f,.136f,hands);
                weight=Mathf.Max(drive,plunge*(1-release));
            }
            else if (Index==3)
            {
                var stab = Window(f,12,25,91,109);
                var lift = Window(f,38,60,80,94);
                var thrust = Window(f,81,89,93,106);
                var run = Mathf.SmoothStep(1f,0f,(f+12f)/26f);
                var step = Mathf.Sin((f+8)*Mathf.PI/23.5f)*run;
                shaft = (-forward+up*(.056f+.41f*lift+.112f*thrust+step*.069f)+right*(.18f+.12f*(1-stab))).normalized;
                grip = shoulder-right*.095f-up*(.274f+step*.042f)+forward*(.09f*step+.16f*Window(f,2,12,14,25));
                var carry = (-forward+right*(.295f+.038f*step)+up*(.24f+.048f*step)).normalized;
                shaft = Vector3.Slerp(shaft,carry,run);
                var rear=Vector3.Lerp(_attacker[0],_attacker[2],.58f)-right*.255f-forward*(.067f+.035f*step)+up*.036f;
                grip = Vector3.Lerp(grip,rear,run);
                var pinned = _player.Chest+up*.017f-shaft*(prop.Reach-.176f+.094f*thrust);
                grip = Vector3.Lerp(grip,pinned,stab);
                spacing = .268f+.073f*run-.038f*lift+.043f*thrust;
                weight = stab;
                assist = 1-Mathf.SmoothStep(0,1,(f-108)/20);
            }
            else if (Index==9)
            {
                var raise = Window(f,42,72,75,82);
                var stab = Window(f,75,82,105,114);
                var outwards = Window(f,105,116,121,142);
                var resting = Mathf.SmoothStep(0,1,(f-120)/36);
                shaft = Vector3.Slerp(-up+right*.19f-forward*.22f,-up,Mathf.Max(stab,raise)).normalized;
                grip = _attacker[0]+right*.32f-forward*.15f+up*.03f;
                grip = Vector3.Lerp(grip,Position(-.06f,1.17f,-.58f),raise);
                grip = Vector3.Lerp(grip,Position(.04f,.91f,-.55f),outwards);
                grip = Vector3.Lerp(grip,Contact(1)+up*(prop.Reach-.108f),stab);
                grip = Vector3.Lerp(grip,shoulder+right*.119f-up*.46f-forward*.17f,resting);
                shaft = Vector3.Slerp(shaft,(-up-right*.17f-forward*.36f).normalized,resting);
                var display=Window(f,117,134,155,183);
                grip+=(up*.084f-forward*.063f)*display;
                shaft=Vector3.Slerp(shaft,(-up+right*.43f-forward*.36f).normalized,display);
                var shove = Window(f,6,21,27,39);
                Hand(13,Contact(0)+forward*.082f,-forward,shove);
                assist = Window(f,48,61,114,128);
                spacing = -.076f;
                weight = Mathf.Max(raise*.6f,stab);
            }
            else
            {
                prop.Visible(f>=-10 && _impact<2);
                var draw = Mathf.SmoothStep(0,1,(f+10)/38);
                var cock = Window(f,29,47,48,55);
                var smash = Window(f,47,55,57,66);
                var flick = Window(f,9,25,28,42);
                grip = Vector3.Lerp(_attacker[0]+right*.31f-forward*.05f,shoulder+right*.18f+up*.085f-forward*.29f,draw);
                grip += (right*.14f+up*.09f+forward*.34f)*cock;
                shaft = Vector3.Slerp(-up+right*(flick*.31f),-right-forward*.43f-up*.16f,smash).normalized;
                grip = Vector3.Lerp(grip,Contact(1)-shaft*prop.Reach,smash);
                var brace = Window(f,1,12,53,64);
                var collar = Vector3.Lerp(_player.Point(5),_player.Point(3),.32f);
                Hand(13,collar-right*.034f+up*.04f+forward*.113f,-forward+up*.15f,brace);
                assist = 0;
                weight = smash;
                release = Mathf.SmoothStep(0,1,(f-56)/9);
            }
            var resistance=Contest(f);
            if (resistance>0)
            {
                var back=Index switch { 0 => .33f, 1 => -.16f, 3 => prop.Reach-.19f, _ => 0f };
                _guardPoint=Wrench(f);
                grip=Vector3.Lerp(grip,_guardPoint-GuardAxis*back,resistance);
                shaft=Vector3.Slerp(shaft,GuardAxis,resistance);
                weight=Mathf.Max(weight,resistance);
            }
            shaft.Normalize();
            var offset = Index is 8 or 9 ? new Vector3(-.081f,-.032f,0) : new Vector3(-.094f,Index==0 ? -.054f : -.044f,0);
            var second = grip+shaft*spacing;
            var hold = 1-release;
            var support = assist*hold;
            Quaternion Align(int index,Vector3 center,Vector3 elbow)
            {
                var axis = (index==7) == (Index is 0 or 1 or 3) ? shaft : -shaft;
                var outside = index==7 ? right : -right;
                var direction = Vector3.ProjectOnPlane(center-elbow,axis);
                var inward = Vector3.ProjectOnPlane(-forward-outside*.65f+up*.25f,axis);
                direction += inward*.135f;
                if (direction.sqrMagnitude<.001f) direction = Vector3.Cross(axis,up);
                if (direction.sqrMagnitude<.001f) direction = Vector3.Cross(axis,forward);
                return Quaternion.LookRotation(axis,Vector3.Cross(axis,-direction.normalized));
            }
            void AimGrip(int index,Vector3 center,float amount)
            {
                var rotation = Align(index,center,_attacker[index-1]);
                var target = center-rotation*(offset*actor.Wrist(index).lossyScale.x);
                Hand(index,target,rotation*Vector3.left,amount);
            }
            AimGrip(primary,grip,hold);
            AimGrip(secondary,second,support);
            var braceWeight = Index==8 ? Window(f,1,12,53,64) : 0f;
            actor.Hold(primary==7 ? hold : support,primary==13 ? hold : Mathf.Max(support,braceWeight),Index==8 ? Vector3.zero : shaft,primary);
            var curl = Index==0 ? .68f : .84f-.55f*release;
            actor.Pose(_attacker,curl,primary,grip,weight,Index==8 ? .26f+.12f*braceWeight : Index==0 ? Mathf.Lerp(.32f,curl,support) : curl);
            if (braceWeight>0)
            {
                var palm = actor.Wrist(13);
                var touch = Quaternion.LookRotation(-right,Vector3.up);
                palm.rotation = Quaternion.Slerp(palm.rotation,touch,braceWeight);
            }
            void Settle(int index,Vector3 center,float amount)
            {
                if (amount<=0) return;
                var wrist = actor.Wrist(index);
                var elbow = actor.Wrist(index-1).position;
                var target = Align(index,center,elbow);
                var neutral = Quaternion.FromToRotation(target*Vector3.left,wrist.position-elbow)*target;
                wrist.rotation = Quaternion.Slerp(wrist.rotation,Quaternion.RotateTowards(neutral,target,Index is 0 or 1 or 3 ? 60f : 42f),amount);
            }
            var hand = actor.Wrist(primary);
            Settle(primary,grip,hold);
            var socket = hand.TransformPoint(offset);
            Settle(secondary,socket+shaft*spacing,support);
            if (Index==1)
            {
                var strike=Window(f,21,26,26.5f,31);
                socket=Vector3.Lerp(socket,grip,Mathf.Max(strike,Mathf.SmoothStep(0,1,(f-96)/7)));
            }
            if (Index==9) socket = Vector3.Lerp(socket,grip,Window(f,75,82,105,114));
            if (Index is 0 or 1 && support>0)
            {
                var delta = actor.Wrist(secondary).TransformPoint(offset)-socket;
                if (Vector3.Dot(delta,shaft)>.07f)
                    shaft = Vector3.Slerp(shaft,delta.normalized,support*(1-weight)*.82f);
            }
            socket=Vector3.Lerp(socket,grip,resistance);
            prop.Move(socket,shaft,Index==1 ? forward : right);
        }

        private void Expression(float frame, float approach, int[] hits)
        {
            var effort = 0f;
            var recoil=0f;
            foreach (var hit in hits)
            {
                effort = Mathf.Max(effort,Window(frame,hit-13,hit-2,hit+2,hit+14));
                recoil=Mathf.Max(recoil,Window(frame,hit,hit+4,hit+5,hit+12));
            }
            var threaten = Window(approach,.12f,.38f,.54f,.84f);
            var breath = Mathf.Sin(frame*.136f+Index);
            var lift = Window(frame,38,58,82,96);
            var gesture = Index switch
            {
                0 => new Vector3(-19,6,-6)*threaten,
                1 => new Vector3(6,-19,23)*threaten,
                2 => new Vector3(41-15*lift,3*breath,4)*Window(frame,-50,-11,76,93),
                3 => new Vector3(11,-12,6)*Window(frame,-28,-9,12,28)-new Vector3(12,4,0)*lift,
                4 => new Vector3(-18,29*breath,22)*threaten+new Vector3(12,-16,19)*Window(frame,25,34,39,50),
                7 => new Vector3(4,13*breath,18)*threaten,
                8 => new Vector3(16,-26,5)*Window(frame,-93,-65,-47,-19),
                9 => new Vector3(6,9*breath,8)*Window(frame,12,24,110,134)+new Vector3(14,0,-6)*Window(frame,139,163,248,269),
                10 => new Vector3(10,21*breath,-9)*threaten +
                      new Vector3(-22,-24,17)*(Window(frame,62,66,67,77)+Window(frame,97,101,102,112)),
                11 => new Vector3(8,6*breath,-7)*Window(frame,136,151,223,245),
                12 => new Vector3(6,4*breath,-7)*Window(frame,48,61,99,115),
                _ => Vector3.zero
            };
            gesture += new Vector3(-8*effort+4*breath+8*recoil,5*Mathf.Sin(frame*.098f),4*breath-3*recoil);
            var snarl = Index is 0 or 4 or 7 or 10 ? threaten : 0f;
            var mouth = Index==11 ? 0f : Index==8 ? .11f*Window(frame,47,55,58,72) : Mathf.Clamp01(.08f+.08f*breath+.79f*effort+.91f*snarl);
            var look=_player.Head.position;
            if (Index==9) look=Vector3.Lerp(look,_prop!.Tip,.66f*Window(frame,116,135,147,163));
            _actor!.Watch(look,gesture,Mathf.Clamp01(.38f+.4f*threaten+.56f*effort),mouth);
        }

        private ExecutionWave? _wave;

        private void Shriek(float approach,float frame)
        {
            var boss = Index==6;
            var onset = boss ? 130f : -74f;
            var since = (frame-onset)/(boss ? ActionRate[Index] : Lead[Index]/ApproachSeconds[Index]);
            if (!_cried && since>=0f)
            {
                _cried = true;
                Cue("event:/mutants/creepies_sons/Twins/Twins1_VO_AlertedScreamAtPlayer",_actor!.Face,boss ? .49f : .42f);
                Cue("event:/mutants/creepies_sons/Demon/DemonVO_attack",_actor.Face,.62f);
            }
            if (!Local) return;
            if (!_third && since>=0 && since<2.45f)
            {
                _wave ??= new ExecutionWave();
                _wave.Pulse(since);
            }
            else if (_wave!=null)
            {
                _wave.Dispose();
                _wave = null;
            }
            if (boss) return;
            if (!_ringing && approach>=.69f && frame<54)
            {
                _ringing = true;
                ExecutionEffects.Ring();
            }
            if (_ringing && frame>=42) ExecutionEffects.FadeRing(Mathf.SmoothStep(1,0,(frame-42)/12));
            if (_ringing && frame>=54)
            {
                ExecutionEffects.StopRing();
                _ringing = false;
            }
        }

        private bool _viewReady;
        private Vector3 _eye;
        private Quaternion _view;

        private Quaternion ForwardView(Vector3 delta)
        {
            var local=Quaternion.Inverse(_facing)*delta;
            var depth=Mathf.Max(.235f,local.z);
            var yaw=Mathf.Atan2(local.x,depth)*Mathf.Rad2Deg;
            var pitch=-Mathf.Atan2(local.y,Mathf.Sqrt(depth*depth+local.x*local.x))*Mathf.Rad2Deg;
            return _facing*Quaternion.Euler(Mathf.Clamp(pitch,-68f,63f),Mathf.Clamp(yaw,-39f,39f),0);
        }

        private void DirectView(float frame, float t, float cry, int[] hits)
        {
            var forward = _facing * Vector3.forward;
            var right = _facing * Vector3.right;
            var eye = _player.Head.position;
            var focus = _actor!.Face;
            var dt = frame - hits[^1];
            var fall = Mathf.SmoothStep(0,1,(dt-2)/26f);
            if (Index==1) fall = Mathf.SmoothStep(0,1,(frame-163)/32);
            if (Index==9) fall = Mathf.SmoothStep(0,1,(frame-231)/32);
            var struggle = Window(t,.02f,.31f,.69f,1);
            var finish = Window(dt,-40,-19,-3,8);
            var shock = _pulse * (_impact%2==0 ? 1 : -1);
            var angle = Index switch
            {
                0 => new Vector3(-17*finish+22*fall+24*Window(frame,25,39,44,64),6*struggle,9*fall),
                1 => new Vector3(3*struggle,-19*finish+21*fall,29*fall),
                2 => new Vector3(14*finish-11*fall,-18*fall,24*fall),
                3 => new Vector3(18*Window(frame,24,34,102,119),-9*finish,-15*fall),
                4 => new Vector3(14*Window(frame,19,32,35,54)-22*finish,7*shock,12*fall),
                5 => new Vector3(11*finish+cry*(10+2*Mathf.Cos(frame*1.3f)),5*cry*Mathf.Sin(frame*.56f),12*fall),
                6 => new Vector3(-16*struggle-13*finish,-18*Window(frame,33,48,63,87),-9*fall),
                7 => new Vector3(17*finish,16*struggle-9*finish,-31*fall),
                8 => new Vector3(8*finish,14*Window(frame,55,60,119,133)*Mathf.Sin(frame*.34f),33*fall),
                9 => new Vector3(-7*finish,13*Window(frame,17,26,94,118),13*finish+49*Mathf.SmoothStep(0,1,(frame-235)/22)),
                10 => new Vector3(11*struggle,-12*struggle+7*shock,-17*fall),
                11 => new Vector3(11*finish,-16*fall,25*fall),
                _ => new Vector3(13*finish-24*_pulse,9*shock,-11*fall)
            };
            if (_prop != null && (Index != 8 || frame is >= -10 and <= 55))
            {
                focus = Vector3.Lerp(focus, _prop.Tip, Mathf.Max(.52f*struggle,.45f*finish));
            }
            if (Index == 1) focus = Vector3.Lerp(focus,Position(-.06f,.6f,-.51f),Window(frame,87,102,160,183));
            if (Index==9) focus = Vector3.Lerp(_actor.Face,_prop!.Tip,Window(frame,51,67,119,148));
            if (Index==11 && frame<40) focus = Vector3.Lerp(focus,_attacker[16],Window(frame,9,19,25,35));
            if (Index==11) focus = Vector3.Lerp(focus,_attacker[10],Window(frame,62,73,78,85));
            if (Index == 7)
            {
                focus = Vector3.Lerp(focus, _attacker[15], .62f*Window(dt,-15,-5,0,6));
            }
            var d = focus - eye;
            var depth = Mathf.Max(.32f,Vector3.Dot(d,forward));
            var track = Window(frame,-Lead[Index],-Lead[Index]*.71f,hits[^1]-6,hits[^1]+9);
            var follow = track*(.62f+.21f*struggle);
            if (Index==1) follow = Mathf.Max(follow,.81f*Window(frame,90,103,169,191));
            if (Index==0) follow = Mathf.Lerp(follow,1,Window(frame,48,65,88,98));
            if (Index==6) follow = Mathf.Max(follow,Window(frame,107,126,185,207));
            if (Index==9) follow = Mathf.Max(follow,Window(frame,48,62,234,259)*.91f);
            if (Index==10) follow = Mathf.Lerp(follow,1,Window(frame,30,48,137,154));
            var up = (_victim[17] - _victim[4]).normalized;
            var pitch = -Mathf.Atan2(d.y,depth)*Mathf.Rad2Deg;
            var yaw = Mathf.Atan2(Vector3.Dot(d,right),depth)*Mathf.Rad2Deg;
            var tilt = Vector3.Dot(up,forward)*23f;
            angle.x = Mathf.Clamp(Mathf.Lerp(tilt,pitch,follow)+angle.x-5f*_pulse,Index is 6 or 9 ? -71f : -52f,39f);
            angle.y += Mathf.Clamp(yaw,-37f,37f)*follow+5f*shock;
            angle.z += 4f*shock-Vector3.Dot(up,right)*11f;
            if (Index==1)
            {
                var supine = Mathf.SmoothStep(0,1,(frame-30)/18);
                angle.x = Mathf.Lerp(angle.x,Mathf.Clamp(pitch,-74f,-19f),supine*.85f);
                angle = Vector3.Lerp(angle,new Vector3(-53f,-39f,-16f),fall);
            }
            if (Index>=13 || Index==11 && frame>94)
            {
                var settle=Index>=13 ? Mathf.SmoothStep(0,1,(frame+Lead[Index])/15) : Mathf.SmoothStep(0,1,(frame-94)/18);
                var look=Vector3.Lerp(_actor.Face,_actor.Center,Index>=13 ? .33f : .11f)-eye;
                var flat=Mathf.Max(.22f,Vector3.Dot(look,forward));
                var vertical=-Mathf.Atan2(look.y,flat)*Mathf.Rad2Deg;
                var turn=Mathf.Atan2(Vector3.Dot(look,right),flat)*Mathf.Rad2Deg;
                var loose=Mathf.SmoothStep(0,1,(dt-4)/26);
                var followAngle=new Vector3(Mathf.Clamp(vertical,-77,51)-4*_pulse,Mathf.Clamp(turn,-57,57)+shock*6,shock*7);
                angle=Vector3.Lerp(angle,Vector3.Lerp(followAngle,new Vector3(-43,31,-21),loose),settle);
            }
            if (Index==16)
            {
                var roll=Mathf.SmoothStep(0,1,(frame-50)/36);
                var drag=Window(frame,182,196,215,234);
                var crawl=Window(frame,77,88,168,184)*Mathf.Sin((frame-82)*Mathf.PI/23);
                var prone=new Vector3(12+5*crawl-13*drag+13*fall,174+6*crawl-23*drag,4*crawl+8*drag+18*fall);
                angle=Vector3.Lerp(angle,prone,roll);
                angle.z+=44*Mathf.Sin(roll*Mathf.PI);
            }
            if (Index==13)
            {
                var dive=Mathf.SmoothStep(0,1,(frame-52)/26);
                angle=Vector3.Lerp(angle,new Vector3(-44-39*dive,-5+4*dive,6-4*dive),Window(frame,37,55,97,119));
            }
            if (Index==14)
                angle=Vector3.Lerp(angle,new Vector3(48,16,-11),Window(frame,48,81,108,130));
            if (Index==19)
            {
                angle=Vector3.Lerp(angle,new Vector3(-17,8,-9),Window(frame,39,55,70,82));
                var turn=CreatureExecution.LegsyTurn(frame);
                angle=Vector3.Lerp(angle,new Vector3(-27+79*turn,-8+67*turn,-9-64*turn),Mathf.SmoothStep(0,1,(frame-62)/16));
            }
            var gaze = _facing*Quaternion.Euler(angle.x,angle.y,angle.z);
            var distance = Mathf.Min((_actor.Center-eye).magnitude,(_actor.Face-eye).magnitude);
            var close = Mathf.SmoothStep(1,0,(distance-.31f)/.46f);
            var evade = Index is 4 or 9 ? .082f : .046f;
            var desired = eye + Vector3.up*(.089f+.026f*close) + forward*(.083f-.151f*close) + right*(evade*close);
            if (Index==16) desired-=forward*(.245f*Mathf.SmoothStep(0,1,(frame-50)/36));
            if (_viewReady)
            {
                var smooth = 1f-Mathf.Exp(-Time.deltaTime*19f);
                gaze = Quaternion.RotateTowards(_view,Quaternion.Slerp(_view,gaze,smooth),245f*Time.deltaTime);
                desired = Vector3.Lerp(_eye,desired,1f-Mathf.Exp(-Time.deltaTime*32f));
            }
            desired = eye + Vector3.ClampMagnitude(desired-eye,.18f);
            void Clear(Vector3 a, Vector3 b, float radius, Vector3 escape)
            {
                var line = b-a;
                var closest = a;
                if (line.sqrMagnitude > .00001f)
                    closest += line * Mathf.Clamp01(Vector3.Dot(desired-a,line)/line.sqrMagnitude);
                var gap = desired-closest;
                if (gap.sqrMagnitude >= radius*radius) return;
                var away = gap + escape*.042f;
                if (away.sqrMagnitude < .00001f) away = escape;
                desired += away.normalized*(radius-gap.magnitude);
            }
            for (var pass = 0; pass < 2; pass++)
            {
                Clear(_player.Chest,_player.Point(3),.157f,Vector3.up+forward);
                for (var a = 6; a <= 12; a += 6)
                {
                    Clear(_player.Point(a),_player.Point(a+1),.103f,Vector3.up);
                    if (Index<13 && Index is not (5 or 6))
                        Clear(_actor.Wrist(a).position,_actor.Wrist(a+1).position,.112f,Vector3.up-forward);
                }
                if (Index<13 && Index is not (5 or 6))
                    Clear(_actor.Wrist(0).position,_actor.Center,Index is 4 or 9 ? .36f : .29f,-forward+right*.3f);
                Clear(_actor.Center,_actor.Face,Index == 6 ? .37f : Index == 5 ? .24f : .231f,-forward);
                desired.y = Mathf.Max(desired.y,_origin.y+.18f);
            }
            if (Index==13)
            {
                desired-=forward*(.41f*Window(frame,0,20,29,48));
                desired=Vector3.Lerp(desired,eye+Vector3.up*.053f+forward*.028f,Mathf.SmoothStep(0,1,(frame-50)/17));
                if (_viewReady) desired=Vector3.Lerp(_eye,desired,1f-Mathf.Exp(-Time.deltaTime*16f));
                desired=_actor.ClearView(desired);
                desired.y=Mathf.Max(_origin.y+.19f,desired.y);
            }
            else if (Index>13)
            {
                var clear=_actor.ClearView(desired);
                desired+=Vector3.ClampMagnitude(clear-desired,.59f);
                desired.y=Mathf.Max(_origin.y+.19f,desired.y);
                if (_viewReady)
                    desired=Vector3.MoveTowards(_eye,desired,(Index is 14 or 19 ? 32f : 8f)*Time.deltaTime);
            }
            if (Index==18 && frame>34)
            {
                var focusPoint=Vector3.Lerp(_actor!.Center,_actor.Face,.28f);
                var tracking=Window(frame,34,50,134,155);
                gaze=Quaternion.Slerp(gaze,Quaternion.LookRotation(focusPoint-desired),tracking);
            }
            if (Index==7)
            {
                var knee=_actor!.Wrist(15).position;
                var framing=Window(frame,74,92,118,129);
                var target=Vector3.Lerp(knee,_actor.Center,.13f);
                var lens=eye+_facing*new Vector3(-.044f,.152f,-.091f);
                desired=Vector3.Lerp(desired,lens,framing);
                gaze=Quaternion.Slerp(gaze,ForwardView(target-desired),framing);
            }
            if (Strain>0 && !Timed && Index is not (7 or 11 or 12))
            {
                var defenseFocus=_prop!=null ? Wrench(frame) : Index is 16 or 19 ? (_victim[10]+_victim[16])*.5f :
                    Vector3.Lerp(_actor!.Face,(_victim[7]+_victim[13])*.5f,.35f);
                if (Index==5) defenseFocus=BlockPoint;
                if (Index is 8 or 9 && _prop!=null) defenseFocus=Vector3.Lerp(defenseFocus,_prop.Tip,.43f);
                if ((defenseFocus-desired).sqrMagnitude>.01f)
                    gaze=Quaternion.Slerp(gaze,Quaternion.LookRotation(defenseFocus-desired),Strain*.96f);
            }
            if (Index==11 && Strain>0)
            {
                desired-=forward*(.105f*Strain);
                gaze=Quaternion.Slerp(gaze,ForwardView(_actor!.Face-desired),Strain);
            }
            if (Index==12)
            {
                var brace=Window(frame,18,37,103,124);
                var focusPoint=Vector3.Lerp(_actor!.Center,_actor.Face,.27f);
                var lens=eye+Vector3.up*.133f-forward*.138f+right*.069f;
                desired=Vector3.Lerp(desired,lens,brace);
                gaze=Quaternion.Slerp(gaze,ForwardView(focusPoint-desired),brace);
            }
            if (_viewReady && Index is 7 or 12)
                gaze=Quaternion.RotateTowards(_view,gaze,205f*Time.deltaTime);
            _eye = _camera!.position = desired;
            _view = _camera.rotation = gaze;
            _viewReady = true;
        }
    }
}
