using System;
using UnityEngine;

namespace Zhixing.Workshop
{
    internal sealed class ReviewSignalView : IDisposable
    {
        static readonly Color Background = new Color32(13, 24, 31, 255);
        static readonly Color Grid = new Color32(51, 78, 89, 255);
        static readonly Color Plot = new Color32(83, 221, 214, 255);
        static readonly Color Reference = new Color32(241, 183, 102, 255);

        public ReviewSignal Data { get; }
        Texture2D heatmap, envelopeTrace;
        int first, last = -1, capture, start;

        internal void Zoom(int a,int b)
        {
            if(Mathf.Abs(a-b)<3 || a<first || b<first || a>last || b>last) return;
            first=Mathf.Min(a,b);
            last=Mathf.Max(a,b);
        }

        public void ResetRange()
        {
            first=0; last=-1;
            Release();
        }

        void Release()
        {
            if(capture!=0 && GUIUtility.hotControl==capture) GUIUtility.hotControl=0;
            capture=0;
        }

        public ReviewSignalView(ReviewSignal data) => Data = data;

        public void Draw(Rect rect, bool envelope, GUIStyle label)
        {
            var plot=new Rect(rect.x+42,rect.y+34,rect.width-60,rect.height-91);
            var evt=Event.current;
            var axis=envelope?Data.envelope_hz:Data.time_ms;
            if(last<0 || last>=axis.Length) last=axis.Length-1;
            int id=GUIUtility.GetControlID(FocusType.Passive,plot);
            bool over=plot.Contains(evt.mousePosition);
            int sample=Mathf.RoundToInt(Mathf.Lerp(first,last,(evt.mousePosition.x-plot.x)/plot.width));
            if(evt.type==EventType.MouseDown && over && evt.button==0)
            {
                start=sample; capture=GUIUtility.hotControl=id; evt.Use();
            }
            if(capture==id && GUIUtility.hotControl==id)
            {
                if(evt.type==EventType.MouseDrag) evt.Use();
                if(evt.type==EventType.MouseUp)
                {
                    Zoom(start,sample);
                    Release(); evt.Use();
                }
            }
            if(evt.type!=EventType.Repaint) return;
            Fill(rect,Background);
            if(envelope) DrawEnvelope(plot,label); else DrawSpectrogram(plot,label);
            Fill(new Rect(plot.x-1,plot.y,1,plot.height),Grid);
            Fill(new Rect(plot.x-1,plot.yMax,plot.width+1,1),Grid);
            string info="横拖选择范围放大   ·   移入读值";
            if(over || capture==id)
            {
                float x=plot.x+plot.width*(sample-first)/(last-first);
                if(capture==id)
                {
                    float anchor=plot.x+plot.width*(start-first)/(last-first);
                    Fill(new Rect(Mathf.Min(x,anchor),plot.y,Mathf.Abs(x-anchor),plot.height),new Color(.4f,.9f,.93f,.24f));
                }
                Fill(new Rect(x,plot.y,1,plot.height),Color.white);
                if(envelope)
                    info=$"{axis[sample]:F2} Hz    /    相对幅值 {Data.envelope_amplitude[sample]:F4}";
                else
                {
                    int row=Mathf.RoundToInt(Mathf.Clamp01((plot.yMax-evt.mousePosition.y)/plot.height)*(Data.frequency_hz.Length-1));
                    float db=Data.min_db*(1-Data.stft_colors[row*axis.Length+sample]/255f);
                    info=$"{axis[sample]:F2} ms     /     {Data.frequency_hz[row]:F1} Hz     /     约 {db:F1} dB";
                }
            }
            GUI.Label(new Rect(rect.x+10,rect.yMax-24,rect.width-15,22),info,label);
        }

        void DrawSpan(Rect plot, Texture2D image,int count,bool bins)
        {
            float denominator=bins?count:count-1;
            float offset=bins ? .5f : 0;
            GUI.DrawTextureWithTexCoords(plot,image,new Rect((first+offset)/denominator,0,(last-first)/denominator,1));
        }

        void DrawSpectrogram(Rect plot, GUIStyle label)
        {
            if (heatmap == null)
            {
                heatmap = new Texture2D(Data.time_ms.Length, Data.frequency_hz.Length, TextureFormat.RGB24, false)
                    { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
                var pixels = new Color32[Data.stft_colors.Length];
                for (int i = 0; i < pixels.Length; i++)
                {
                    float level = Mathf.Clamp01(Data.stft_colors[i] / 255f);
                    pixels[i] = level < 0.62f
                        ? Color.Lerp(new Color32(10, 23, 39, 255), new Color32(33, 168, 163, 255), level / 0.62f)
                        : Color.Lerp(new Color32(33, 168, 163, 255), new Color32(253, 203, 112, 255), (level - 0.62f) / 0.38f);
                }
                heatmap.SetPixels32(pixels);
                heatmap.Apply(false, true);
            }
            DrawSpan(plot,heatmap,Data.time_ms.Length,true);
            FrameLabels(plot, label, Data.time_ms[first], Data.time_ms[last],
                Data.frequency_hz[Data.frequency_hz.Length - 1] / 1000, "时间 ms", "频率 kHz");
            GUI.Label(new Rect(plot.x + 64, plot.y - 25, plot.width - 64, 20),
                "STFT 频谱强度   " + Data.min_db + " 至 0 dB", label);
        }

        void DrawEnvelope(Rect plot, GUIStyle label)
        {
            float high = Data.envelope_hz[Data.envelope_hz.Length - 1];
            for (int i = 1; i <= 4; i++)
                Fill(new Rect(plot.x, plot.y + plot.height * i / 4, plot.width, 1), Grid);

            if (envelopeTrace == null) BuildTrace(high);
            DrawSpan(plot,envelopeTrace,Data.envelope_hz.Length,false);
            for (int order = 1; order <= 3; order++)
            {
                float marker = Data.reference_hz * order;
                if(marker<Data.envelope_hz[first] || marker>Data.envelope_hz[last]) continue;
                float x=plot.x+Mathf.InverseLerp(Data.envelope_hz[first],Data.envelope_hz[last],marker)*plot.width;
                for (float y = plot.y + 4; y < plot.yMax - 3; y += 9)
                    Fill(new Rect(x, y, order == 1 ? 2 : 1, 4), Reference);
            }
            FrameLabels(plot, label, Data.envelope_hz[first], Data.envelope_hz[last], 1, "频率 Hz", "相对幅值");
            GUI.Label(new Rect(plot.x + 64, plot.y - 25, plot.width - 64, 20),
                $"{Data.reference_code} 参考 {Data.reference_hz:F1} Hz    虚线标出倍频", label);
        }

        static void FrameLabels(Rect plot, GUIStyle label, float low, float high, float maxY, string xUnit, string yUnit)
        {
            for (int i = 0; i <= 4; i++)
            {
                float t = i / 4f;
                float x = plot.x + t * plot.width;
                var tick = new Rect(x - 12, plot.yMax + 1, 41, 22);
                GUI.Label(tick, Mathf.Lerp(low, high, t).ToString("F0"), label);
            }
            for (int i = 0; i <= 2; i++)
            {
                float t = i / 2f;
                GUI.Label(new Rect(plot.x - 34, plot.yMax - t * plot.height - 9, 34, 22),
                    (maxY * t).ToString("0.#"), label);
            }
            GUI.Label(new Rect(plot.x - 36, plot.y - 25, 94, 20), yUnit, label);
            GUI.Label(new Rect(plot.xMax - 62, plot.yMax + 32, 105, 21), xUnit, label);
        }

        void BuildTrace(float high)
        {
            const int width = 960, height = 500;
            var pixels = new Color32[width * height];
            var previous = new Vector2(0, 1);
            for (int i = 0; i < Data.envelope_hz.Length; i++)
            {
                var next = new Vector2(1 + (width - 3) * Data.envelope_hz[i] / high,
                    1 + (height - 3) * Mathf.Clamp01(Data.envelope_amplitude[i]));
                var delta = next - previous;
                int steps = Mathf.Max(1, Mathf.CeilToInt(Mathf.Max(Mathf.Abs(delta.x), Mathf.Abs(delta.y))));
                for (int step = 0; step <= steps; step++)
                {
                    var sample = Vector2.Lerp(previous, next, (float)step / steps);
                    int x = Mathf.RoundToInt(sample.x), y = Mathf.RoundToInt(sample.y);
                    pixels[y * width + x] = Plot;
                    pixels[y * width + x + 1] = Plot;
                    pixels[(y + 1) * width + x] = Plot;
                }
                previous = next;
            }
            envelopeTrace = new Texture2D(width, height, TextureFormat.RGBA32, false)
                { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            envelopeTrace.SetPixels32(pixels);
            envelopeTrace.Apply(false, true);
        }

        static void Fill(Rect rect, Color color)
        {
            Color old = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = old;
        }

        public void Dispose()
        {
            Release();
            if (heatmap != null) UnityEngine.Object.Destroy(heatmap);
            if (envelopeTrace != null) UnityEngine.Object.Destroy(envelopeTrace);
        }
    }
}
