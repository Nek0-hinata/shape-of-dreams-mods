using System;
using UnityEngine;
using UnityEngine.UI;

namespace ShapeOfDreamsSkillControl
{
    /// <summary>
    /// Procedural vector sparkline / area chart drawn directly via MaskableGraphic VertexHelper.
    /// Zero textures, zero allocations per frame, dirty-checked samples, strict C# 5.0.
    /// </summary>
    internal sealed class DpsSparklineGraphic : MaskableGraphic
    {
        private readonly float[] _samples = new float[30];
        private float _peakValue;
        private bool _hasPopulatedOnce;

        public Color FillBottomColor = new Color(0.28f, 0.82f, 0.88f, 0.02f);
        public Color FillTopColor = new Color(0.28f, 0.82f, 0.88f, 0.30f);
        public Color LineColor = new Color(0.28f, 0.82f, 0.88f, 0.95f);
        public Color GridColor = new Color(1f, 1f, 1f, 0.09f);
        public float LineThickness = 2f;

        public float PeakValue
        {
            get { return _peakValue; }
        }

        public void SetSamples(float[] data)
        {
            float peak = 0f;
            int n = _samples.Length;
            bool changed = !_hasPopulatedOnce;
            if (data == null || data.Length == 0)
            {
                for (int i = 0; i < n; i++)
                {
                    if (_samples[i] != 0f)
                    {
                        _samples[i] = 0f;
                        changed = true;
                    }
                }
            }
            else if (data.Length == n)
            {
                for (int i = 0; i < n; i++)
                {
                    float v = Sanitize(data[i]);
                    if (Math.Abs(_samples[i] - v) > 0.001f)
                    {
                        _samples[i] = v;
                        changed = true;
                    }
                    if (v > peak) peak = v;
                }
            }
            else
            {
                for (int i = 0; i < n; i++)
                {
                    int srcIdx = data.Length - n + i;
                    float v = srcIdx >= 0 ? Sanitize(data[srcIdx]) : 0f;
                    if (Math.Abs(_samples[i] - v) > 0.001f)
                    {
                        _samples[i] = v;
                        changed = true;
                    }
                    if (v > peak) peak = v;
                }
            }

            if (Math.Abs(_peakValue - peak) > 0.001f)
            {
                _peakValue = peak;
                changed = true;
            }
            _hasPopulatedOnce = true;
            if (changed)
            {
                SetVerticesDirty();
            }
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            Rect r = rectTransform.rect;
            if (r.width <= 4f || r.height <= 4f) return;

            float xMin = r.xMin;
            float yMin = r.yMin + 1f;
            float usableH = Math.Max(2f, r.height - 3f);
            float yMax = yMin + usableH;
            int n = _samples.Length;
            float stepX = r.width / Math.Max(1, n - 1);

            // Subtle baseline & 50% horizontal guide
            AddRect(vh, xMin, yMin, xMin + r.width, yMin + 1f, GridColor);
            float midY = yMin + usableH * 0.5f;
            AddRect(vh, xMin, midY, xMin + r.width, midY + 1f, new Color(GridColor.r, GridColor.g, GridColor.b, GridColor.a * 0.6f));

            if (_peakValue <= 0.001f)
            {
                return;
            }

            float invPeak = 1f / _peakValue;
            float halfT = Math.Max(0.75f, LineThickness * 0.5f);

            // 1. Area gradient quads
            for (int i = 0; i < n - 1; i++)
            {
                float x0 = xMin + stepX * i;
                float x1 = xMin + stepX * (i + 1);
                float h0 = Mathf.Clamp01(_samples[i] * invPeak) * usableH;
                float h1 = Mathf.Clamp01(_samples[i + 1] * invPeak) * usableH;
                float py0 = yMin + h0;
                float py1 = yMin + h1;
                if (h0 <= 0.01f && h1 <= 0.01f) continue;

                int idx = vh.currentVertCount;
                Color32 bCol = FillBottomColor;
                Color32 t0 = Color.Lerp(FillBottomColor, FillTopColor, Mathf.Clamp01(h0 / usableH));
                Color32 t1 = Color.Lerp(FillBottomColor, FillTopColor, Mathf.Clamp01(h1 / usableH));
                vh.AddVert(new Vector3(x0, yMin, 0f), bCol, Vector2.zero);
                vh.AddVert(new Vector3(x0, py0, 0f), t0, Vector2.zero);
                vh.AddVert(new Vector3(x1, py1, 0f), t1, Vector2.zero);
                vh.AddVert(new Vector3(x1, yMin, 0f), bCol, Vector2.zero);
                vh.AddTriangle(idx, idx + 1, idx + 2);
                vh.AddTriangle(idx, idx + 2, idx + 3);
            }

            // 2. Crisp top polyline
            Color32 lineCol = LineColor;
            for (int i = 0; i < n - 1; i++)
            {
                float x0 = xMin + stepX * i;
                float x1 = xMin + stepX * (i + 1);
                float py0 = Mathf.Clamp(yMin + Mathf.Clamp01(_samples[i] * invPeak) * usableH, yMin, yMax);
                float py1 = Mathf.Clamp(yMin + Mathf.Clamp01(_samples[i + 1] * invPeak) * usableH, yMin, yMax);
                AddLine(vh, new Vector2(x0, py0), new Vector2(x1, py1), halfT, lineCol);
            }
        }

        private static void AddRect(VertexHelper vh, float x0, float y0, float x1, float y1, Color32 col)
        {
            int idx = vh.currentVertCount;
            vh.AddVert(new Vector3(x0, y0, 0f), col, Vector2.zero);
            vh.AddVert(new Vector3(x0, y1, 0f), col, Vector2.zero);
            vh.AddVert(new Vector3(x1, y1, 0f), col, Vector2.zero);
            vh.AddVert(new Vector3(x1, y0, 0f), col, Vector2.zero);
            vh.AddTriangle(idx, idx + 1, idx + 2);
            vh.AddTriangle(idx, idx + 2, idx + 3);
        }

        private static void AddLine(VertexHelper vh, Vector2 a, Vector2 b, float halfWidth, Color32 col)
        {
            Vector2 d = b - a;
            float len = d.magnitude;
            if (len <= 0.001f) return;
            Vector2 n = new Vector2(-d.y / len, d.x / len) * halfWidth;
            int idx = vh.currentVertCount;
            vh.AddVert(a - n, col, Vector2.zero);
            vh.AddVert(a + n, col, Vector2.zero);
            vh.AddVert(b + n, col, Vector2.zero);
            vh.AddVert(b - n, col, Vector2.zero);
            vh.AddTriangle(idx, idx + 1, idx + 2);
            vh.AddTriangle(idx, idx + 2, idx + 3);
        }

        private static float Sanitize(float v)
        {
            if (float.IsNaN(v) || float.IsInfinity(v) || v < 0f) return 0f;
            return v;
        }
    }
}
