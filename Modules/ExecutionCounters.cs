using UnityEngine;

namespace MoreThanLittleThings.Modules;

internal sealed partial class ExecutionPreview
{
    private sealed partial class Playback
    {
        private float _counterElapsed;

        private void CounterReach(int hand,Vector3 goal,float strength)
        {
            var shoulder=_escape[hand-2];
            var wrist=shoulder+Vector3.ClampMagnitude(goal-shoulder,.59f);
            var shift=(wrist-_escape[hand])*strength;
            _escape[hand]+=shift;
            _escape[hand-1]+=shift*.57f;
            _escape[hand==7 ? 18 : 20]+=shift;
            if (hand==7) _player.LeftHold=strength;
            else _player.RightHold=strength;
        }

        private void PeelFree(float t,Vector3 front,Vector3 right)
        {
            var up=Vector3.up;
            var peel=Window(t,0,.18f,.27f,.55f);
            var release=Mathf.Clamp01((t-.24f)/.69f);
            var fall=release*release;
            var land=Window(t,.84f,1.02f,1.08f,1.54f);
            var drift=Mathf.SmoothStep(0,1,(t-.13f)/.93f);
            var pivot=_victim[0];
            var ground=_escape[0];
            var center=Vector3.Lerp(pivot,ground,drift)+right*(.21f*Mathf.Sin(Mathf.PI*drift));
            center.y=Mathf.Lerp(pivot.y,ground.y,fall)-.31f*land+.048f*peel;
            for (var j=0;j<Points;j++)
            {
                var foot=j is 10 or 16 or 19 or 21;
                var upper=j is 1 or 2 or 3 or 4 or 5 or 6 or 7 or 11 or 12 or 13 or 17 or 18 or 20;
                var dir=j is 8 or 9 or 10 or 19 ? -1f : 1f;
                var settle=Mathf.SmoothStep(0,1,(t-(foot ? .24f : .35f))/(foot ? .58f : .75f));
                var goal=Vector3.Lerp(_victim[j]-pivot,_escape[j]-ground,settle);
                if (foot) goal+=up*(.31f*land)+right*(.113f*dir*land);
                if (j is 9 or 15) goal+=front*(.24f*land)+up*(.19f*land);
                if (upper) goal+=front*(.21f*land)-up*(.085f*land);
                _escape[j]=center+goal;
            }
            for (var h=7;h<=13;h+=6)
            {
                var side=h==7 ? -1 : 1;
                var shoulder=_escape[h-2];
                CounterReach(h,shoulder+right*(side*(.14f+.35f*peel))+front*.19f+up*.095f,peel);
                CounterReach(h,shoulder+right*side*.26f+front*.29f-up*.42f,Window(t,.41f,.82f,1.04f,1.49f));
            }
        }

        private float _eliseFloor;

        private void StartEliseFall()
        {
            for (var j=0;j<17;j++) _attacker[j]=_actor!.Wrist(j).position;
            var landing=_attacker[0]-_facing*Vector3.right*.83f;
            _eliseFloor=Physics.Raycast(landing+Vector3.up*.9f,Vector3.down,out var ground,2.1f,
                Construction.Utils.Layers.GroundMask,QueryTriggerInteraction.Ignore) && ground.normal.y>.55f
                ? ground.point.y : _origin.y;
        }

        private void EliseFall(float t,Vector3 front,Vector3 right)
        {
            var up=Vector3.up;
            var recoil=Window(t,.28f,.41f,.48f,.74f);
            var slide=Mathf.SmoothStep(0,1,(t-.33f)/.56f);
            var drop=Mathf.Clamp01((t-.405f)/.445f);
            var roll=Mathf.SmoothStep(0,1,(t-.306f)/.59f);
            var bounce=Window(t,.85f,.913f,.925f,1.08f);
            var pivot=_attacker[0];
            var floor=Mathf.Lerp(_origin.y,_eliseFloor,slide);
            var hip=pivot-right*(.76f*slide)+front*(.11f*slide);
            hip.y=Mathf.Lerp(pivot.y,_eliseFloor+.177f,drop*drop)+.045f*recoil+.026f*bounce;
            var turn=Quaternion.AngleAxis(83*roll+7*recoil-4*bounce,front)*Quaternion.AngleAxis(27*roll+9*recoil,right);
            Vector3 At(float x,float y,float z) => hip+right*x+up*y+front*z;
            for (var j=0;j<Points;j++)
            {
                var p=hip+turn*(_attacker[j]-pivot);
                if (j is 4 or 17) p+=(-right*.09f+front*.085f)*recoil;
                if (j is 6 or 7 or 12 or 13 or 18 or 20)
                {
                    var caught=j is 12 or 13 or 20;
                    var reach=Mathf.SmoothStep(0,1,(t-(caught ? .33f : .45f))/(caught ? .42f : .57f));
                    var goal=j switch
                    {
                        12 => At(-.39f,-.065f,-.298f),
                        13 => At(-.165f,-.093f,-.458f),
                        20 => At(-.073f,-.092f,-.512f),
                        6 => At(-.264f,.247f,.197f),
                        7 => At(-.098f,.151f,-.037f),
                        _ => At(.026f,.104f,-.098f)
                    };
                    p=Vector3.Lerp(p,goal,reach);
                }
                if (j is 9 or 10 or 15 or 16 or 19 or 21)
                {
                    var trailing=j is 9 or 10 or 19;
                    var tuck=Mathf.SmoothStep(0,1,(t-(trailing ? .39f : .32f))/.57f);
                    var goal=j switch
                    {
                        9 => At(.30f,.137f,-.31f),
                        15 => At(.39f,-.071f,-.109f),
                        10 or 19 => At(.553f,.047f,.079f),
                        _ => At(.683f,-.066f,.196f)
                    };
                    if (j is 19 or 21) goal+=front*.146f;
                    p=Vector3.Lerp(_attacker[j],goal,tuck)+up*((trailing ? .293f : .105f)*Mathf.Sin(Mathf.PI*tuck));
                }
                p.y=Mathf.Max(p.y,floor+(j is 4 or 17 ? .133f : .076f));
                _recoverPose[j]=p;
            }
            _actor!.Hold(1-roll,1-roll);
            _actor.Down(_recoverPose);
            if (_counterElapsed<.85f && t>=.85f) Cue("event:/player/foley/body_fall",hip,.63f);
        }

        private void FightBack(float t,Vector3 front,Vector3 right)
        {
            var up=Vector3.up;
            var punch=Index is 11 or 10;
            var wind=Window(t,0,.14f,.16f,.285f);
            var drive=Window(t,.12f,.278f,.34f,.67f);
            var impact=Window(t,.274f,.398f,.445f,.91f);
            var stagger=Mathf.SmoothStep(0,1,(t-.287f)/.53f);
            var brace=Window(t,0,.09f,.26f,.52f);
            var twist=Quaternion.AngleAxis(18*wind-27*drive,up);
            var pivot=_escape[0];
            for (var j=0;j<Points;j++)
            {
                if (j is 0 or 8 or 9 or 10 or 14 or 15 or 16 or 19 or 21) continue;
                var weight=j==1 ? .44f : 1;
                var reach=up*(.146f*drive)+front*(.145f*drive-.078f*wind);
                _escape[j]=pivot+Quaternion.Slerp(Quaternion.identity,twist,weight)*(_escape[j]-pivot)+reach*weight;
            }
            var target=Index==7 ? _attacker[15] : punch ? _attacker[4] : _attacker[2];
            var strike=target-up*.045f-front*.052f;
            if (Index==11)
            {
                CounterReach(7,_escape[2]-right*.17f+up*.205f+front*.065f,brace);
                var toward=(target-_escape[11]).normalized;
                strike=target-toward*.177f-up*.016f;
            }
            else CounterReach(7,strike-right*.102f,brace);
            CounterReach(13,_escape[11]+right*.24f+front*.086f-up*.075f,wind);
            CounterReach(13,strike+right*(punch ? .012f : .107f),drive);
            if (Index==11)
                _escape[20]=Vector3.Lerp(_escape[20],_escape[13]+(target-_escape[13]).normalized*.14f,drive);
            if (!punch) CounterReach(7,strike-right*.115f,drive);
            if (_counterElapsed<.28f && t>=.28f)
                GameTools.PlayEvent(GameTools.ResolveEvent("creepyHitsFlesh","CreepyHits"),target,.55f);

            if (Index==11)
            {
                EliseFall(t,front,right);
                return;
            }
            var hip=_attacker[0];
            var side=Index==7 ? -1 : 1;
            var away=front*(punch ? .48f : .53f)+right*(side*(punch ? .58f : .22f));
            var push=Quaternion.AngleAxis(23*side*stagger,up)*Quaternion.AngleAxis(-18*impact,right);
            for (var j=0;j<Points;j++)
            {
                var foot=j is 10 or 16 or 19 or 21;
                var head=j is 4 or 17;
                var weight=j is 0 or 8 or 14 ? .38f : j is 9 or 15 ? .22f : 1;
                var follow=foot ? Mathf.SmoothStep(0,1,(t-(j is 10 or 19 ? .43f : .32f))/.46f) : stagger;
                var angle=Quaternion.Slerp(Quaternion.identity,push,weight);
                var recoil=front*((head ? .143f : .067f)*impact*weight);
                var at=hip+angle*(_attacker[j]-hip)+away*follow+recoil;
                if (foot) at.y+=.128f*Mathf.Sin(follow*Mathf.PI);
                else at.y+=.085f*impact-.078f*stagger;
                if (j is 6 or 7 or 12 or 13 or 18 or 20)
                {
                    var handSide=j is 6 or 7 or 18 ? 1 : -1;
                    at+=right*(.265f*handSide*impact)+up*(.136f*impact);
                }
                if (Index==7 && j is 15 or 16 or 21)
                {
                    var plant=hip+right*(-.19f)+front*.22f+away*follow;
                    plant.y=_origin.y+(j==15 ? .48f : .118f);
                    at=Vector3.Lerp(at,plant,stagger);
                }
                _recoverPose[j]=at;
            }
            _actor!.Hold(1-stagger,1-stagger);
            _actor.Pose(_recoverPose,.4f*(1-stagger),2,_recoverPose[2],0);
        }
    }
}
