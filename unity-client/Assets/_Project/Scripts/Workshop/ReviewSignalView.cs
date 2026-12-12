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

        public ReviewSignalView(ReviewSignal data) => Data = data;

        public void Draw(Rect rect, bool envelope, GUIStyle label)
        {
            if (Event.current.type != EventType.Repaint) return;
            Fill(rect, Background);
            var plot = new Rect(rect.x + 46, rect.y + 30, rect.width - 63, rect.height - 69);
            if (envelope) DrawEnvelope(plot, label);
            else DrawSpectrogram(plot, label);
            Fill(new Rect(plot.x - 1, plot.y, 1, plot.height), Grid);
            Fill(new Rect(plot.x - 1, plot.yMax, plot.width + 1, 1), Grid);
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
            GUI.DrawTexture(plot, heatmap);
            FrameLabels(plot, label, Data.time_ms[0], Data.time_ms[Data.time_ms.Length - 1],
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
            GUI.DrawTexture(plot, envelopeTrace);
            for (int order = 1; order <= 3; order++)
            {
                float marker = Data.reference_hz * order;
                if (marker > high) break;
                float x = plot.x + marker / high * plot.width;
                for (float y = plot.y + 4; y < plot.yMax - 3; y += 9)
                    Fill(new Rect(x, y, order == 1 ? 2 : 1, 4), Reference);
            }
            FrameLabels(plot, label, 0, high, 1, "频率 Hz", "相对幅值");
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
            GUI.Label(new Rect(plot.center.x - 28, plot.yMax + 19, 105, 21), xUnit, label);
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
            if (heatmap != null) UnityEngine.Object.Destroy(heatmap);
            if (envelopeTrace != null) UnityEngine.Object.Destroy(envelopeTrace);
        }
    }
}
