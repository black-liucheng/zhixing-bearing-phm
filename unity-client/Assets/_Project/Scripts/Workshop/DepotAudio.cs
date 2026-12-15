using UnityEngine;

namespace Zhixing.Workshop
{
    // Short local synth cues, no external assets or network dependency.
    internal sealed class DepotAudio : MonoBehaviour
    {
        AudioSource effects, vent;
        AudioClip tap, step, latch, fan;
        float stride;
        public float Gain = .45f;
        public bool Muted;
        public string Caption { get; private set; }
        float until;

        void Awake()
        {
            effects=gameObject.AddComponent<AudioSource>();
            var emitter=new GameObject("Ventilation");
            emitter.transform.SetParent(transform,false);
            emitter.transform.localPosition=new Vector3(-4,3,2);
            vent=emitter.AddComponent<AudioSource>();
            vent.loop=true; vent.spatialBlend=.85f; vent.minDistance=3;
            tap=Tone(680,.055f,.09f);
            step=Tone(85,.16f,.44f);
            latch=Tone(328,.26f,.53f);
            fan=Tone(60,2,.13f,true);
            vent.clip=fan;
        }

        static AudioClip Tone(int frequency,float seconds,float mix,bool loop=false)
        {
            const int rate=22050;
            var data=new float[(int)(rate*seconds)];
            var noise=new System.Random(frequency);
            float air=0;
            for(int i=0;i<data.Length;i++)
            {
                float t=(float)i/rate, phase=2*Mathf.PI*frequency*t;
                air=Mathf.Lerp(air,(float)noise.NextDouble()*2-1,.25f);
                float envelope=loop ? 1 : Mathf.Min(1,t*650)*Mathf.Exp(-7*t/seconds);
                data[i]=envelope*(.18f*Mathf.Sin(phase)+.073f*Mathf.Sin(phase*2)+mix*air);
            }
            var clip=AudioClip.Create("Depot "+frequency,data.Length,1,rate,false);
            clip.SetData(data,0);
            return clip;
        }

        public void Tick(bool walking,float distance)
        {
            effects.volume=Muted?0:Gain;
            vent.volume=effects.volume*.16f;
            if(walking && !vent.isPlaying) vent.Play();
            if(!walking && vent.isPlaying) vent.Stop();
            if(Time.unscaledTime>until) Caption=null;
            stride+=distance;
            if(stride>.87f) {stride=0; effects.PlayOneShot(step); Caption="脚步"; until=Time.unscaledTime+.23f;}
        }

        public void Click(bool cover=false)
        {
            effects.PlayOneShot(cover?latch:tap);
            if(cover) {Caption="外罩已打开"; until=Time.unscaledTime+1.3f;}
        }

        void OnDestroy()
        {
            Destroy(tap); Destroy(latch); Destroy(step); Destroy(fan);
        }
    }
}
