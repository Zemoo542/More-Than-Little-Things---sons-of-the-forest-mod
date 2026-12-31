using UnityEngine;

namespace MoreThanLittleThings.Modules;

internal sealed partial class ExecutionPreview
{
    private sealed partial class Playback
    {
        private void Kneel(float amount)
        {
            _player.LeftHold=_player.RightHold=.42f*amount;
            if (amount<=0) return;
            var clock=Now-HoldAt;
            var lean=Drive(clock);
            var lift=amount*Window(clock,.23f,1.21f,1.65f,2.25f);
            var pivot=_victim[0];
            var rock=Quaternion.AngleAxis(amount*12*lean+9*lift,_facing*Vector3.right);
            var shift=_facing*new Vector3(.042f*amount*Mathf.Sin(clock*5),.125f*lift,.105f*lift);
            for (var j=0;j<Points;j++)
            {
                if (j is 9 or 10 or 15 or 16 or 19 or 21) continue;
                _victim[j]=pivot+shift+rock*(_victim[j]-pivot);
                if (j is 7 or 13 or 18 or 20)
                    _victim[j]+=_facing*new Vector3(j is 7 or 18 ? -.19f : .19f,.16f,.22f)*lift;
                if (j is 0 or 8 or 14) continue;
                _attacker[j]+=_facing*new Vector3(.05f*lean,-.04f*lean,-.075f*lean)*amount;
            }
        }

        private void Tackle(float t,Vector3 front,Vector3 right)
        {
            float Ease(float start,float end) => Mathf.SmoothStep(0,1,(t-start)/(end-start));
            var up=Vector3.up;
            var load=Window(t,0,.13f,.16f,.34f);
            var launch=Ease(.135f,.47f);
            var hit=Ease(.36f,.54f);
            var drop=Ease(.43f,.81f);
            var bounce=Window(t,.79f,.88f,.91f,1.05f);
            var post=Ease(.98f,1.31f);
            var rise=Ease(1.28f,2.06f);
            var land=Ease(.59f,.82f);
            var hip=_attacker[0];
            var spine=_attacker[4]-hip;
            var lean=Mathf.Atan2(Vector3.Dot(spine,front),spine.y)*Mathf.Rad2Deg;
            var tilt=Quaternion.AngleAxis(13*hit+(77-lean)*drop-6*bounce,right);
            var back=Vector3.Lerp(hip,Position(.06f,.83f,1.39f),hit);
            back=Vector3.Lerp(back,Position(.08f,.185f,1.49f),drop)+up*(.047f*bounce);
            var dive=Quaternion.AngleAxis(-9*load+36*launch+22*drop-27*post,right);
            var body=Vector3.Lerp(_victim[0],Position(-.04f,.66f,.79f),launch)-front*(.08f*load);
            body=Vector3.Lerp(body,Position(-.07f,.45f,1.04f),land)+up*(.055f*bounce);
            body=Vector3.Lerp(body,Position(-.13f,.54f,.74f),post);
            for (var j=0;j<Points;j++)
            {
                var foot=j is 10 or 16 or 19 or 21;
                var leg=foot || j is 9 or 15;
                var side=j is 9 or 10 or 19 ? -1 : 1;
                var at=back+tilt*(_attacker[j]-hip);
                if (leg)
                {
                    var step=Ease(side<0 ? .43f : .34f,side<0 ? .84f : .74f);
                    var rest=Position(.08f-side*.26f,foot ? .12f : .32f,foot ? .72f : 1.08f);
                    if (j is 19 or 21) rest+=up*.145f;
                    at=Vector3.Lerp(_attacker[j],rest,step)+up*(.18f*Mathf.Sin(step*Mathf.PI));
                }
                if (j is 6 or 7 or 12 or 13 or 18 or 20)
                {
                    var sign=j is 6 or 7 or 18 ? 1 : -1;
                    var spread=Position(.08f+.61f*sign,.103f,1.86f+sign*.18f);
                    if (j is 6 or 12) spread-=right*(.21f*sign);
                    if (j is 18 or 20) spread+=right*(.13f*sign);
                    at=Vector3.Lerp(at,spread,drop)+up*(.19f*Mathf.Sin(hit*Mathf.PI)+.1f*bounce);
                }
                at.y=Mathf.Max(_origin.y+.09f,at.y);
                _recoverPose[j]=at;
                var p=body+dive*(_victim[j]-_victim[0]);
                if (leg)
                {
                    var trail=Ease(.23f,.82f);
                    var knee=Position(side*.25f,.115f,foot ? .15f : .71f);
                    if (j is 19 or 21) knee-=front*.126f;
                    p=Vector3.Lerp(_victim[j],knee,trail)+up*((foot ? .23f : .075f)*Mathf.Sin(trail*Mathf.PI));
                    p=Vector3.Lerp(p,Position(side*.26f,foot ? .115f : .4f,side<0 ? .11f : .76f),post);
                }
                _escape[j]=Vector3.Lerp(p,_escape[j],rise);
            }
            _actor!.Hold(.1f,.1f);
            _actor.Ground(_recoverPose,_origin.y);
            _actor.Down(_recoverPose);
            var wrap=Window(t,.14f,.4f,.88f,1.19f);
            for (var h=7;h<=13;h+=6)
            {
                var side=h==7 ? -1 : 1;
                var waist=_actor.Wrist(0).position+right*(side*.185f)+front*.075f;
                var plant=Window(t,.88f,1.14f,1.36f,1.72f);
                CounterReach(h,Vector3.Lerp(waist,Position(side*.38f,.086f,1.36f),plant),Mathf.Max(wrap,plant));
            }
            if (_counterElapsed<.39f && t>=.39f)
                GameTools.PlayEvent(GameTools.ResolveEvent("creepyHitsFlesh","CreepyHits"),back,.65f);
            if (_counterElapsed<.81f && t>=.81f)
                Cue("event:/player/foley/body_fall_huge",back,.87f);
        }
    }
}
