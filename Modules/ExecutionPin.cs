using UnityEngine;

namespace MoreThanLittleThings.Modules;

internal sealed partial class ExecutionPreview
{
    private sealed partial class Playback
    {
        private void BurnRecoil(float t,Vector3 front,Vector3 right)
        {
            var up=Vector3.up;
            var recoil=Window(t,.15f,.33f,.44f,1.08f);
            var first=Mathf.SmoothStep(0,1,(t-.16f)/.37f);
            var second=Mathf.SmoothStep(0,1,(t-.47f)/.51f);
            var fade=Mathf.SmoothStep(0,1,(t-.16f)/.35f);
            var center=_attacker[0]+front*(.19f*first+.13f*second)-up*(.071f*recoil);
            var torso=Quaternion.AngleAxis(19*recoil-8*second,up)*Quaternion.AngleAxis(8*recoil-5*second,right);
            Vector3 At(float x,float y,float z) => center+torso*(_facing*new Vector3(x,y,z));
            void Set(int j,Vector3 p) => _recoverPose[j]=Vector3.Lerp(_recoverPose[j],p,fade);
            Set(0,center);
            Set(1,At(0,.11f,0));
            Set(2,At(0,.265f,0));
            Set(3,At(0,.505f,-.02f));
            Set(4,At(0,.627f,-.046f));
            Set(17,At(0,.826f,-.086f));
            for (var hand=7;hand<=13;hand+=6)
            {
                var side=hand==7 ? 1 : -1;
                var step=hand==7 ? first : second;
                var lift=Window(t,hand==7 ? .26f : .42f,.62f,.72f,1.21f);
                Set(hand-2,At(.185f*side,.48f,0));
                Set(hand-1,At(.38f*side,.195f+.16f*lift,-.142f));
                Set(hand,At(side*(.25f+.069f*recoil),.12f+.32f*recoil+.16f*lift,-.34f));
                Set(hand==7 ? 18 : 20,At(.27f*side,.2f+.32f*recoil+.16f*lift,-.43f));
                Set(hand+1,At(.1f*side,0,0));
                var move=front*(.32f*step)+up*(.11f*Mathf.Sin(step*Mathf.PI));
                _recoverPose[hand+2]+=move*.48f;
                _recoverPose[hand+3]+=move;
                _recoverPose[hand==7 ? 19 : 21]+=move;
            }
            _actor!.Hold(1-fade,0);
            _actor.Ground(_recoverPose,_origin.y);
            _actor.Pose(_recoverPose,.7f*(1-fade),7,_recoverPose[7],0);
        }
    }
}
