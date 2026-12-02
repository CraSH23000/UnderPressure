using UnityEngine;
using UnityEngine.UI;

namespace UnderPressure
{
    /// <summary>
    /// The outlet's holographic readout, floating over its portal: what the disposal service owes you (green, +$12)
    /// or you owe it (red, -$3), in whole dollars (cents add up underneath), with the rate per pipe under it. Idle it
    /// just reads DISPOSAL. Faces the camera, flickers a little, and spins the portal's swirl.
    /// </summary>
    public class OutletDisplay : MonoBehaviour
    {
        const float PxW = 300f, PxH = 130f, WorldW = 1.25f;
        static readonly Color Holo = new Color(0.75f, 0.55f, 1f);
        static readonly Color Pay = new Color(0.35f, 1f, 0.45f);
        static readonly Color Owe = new Color(1f, 0.3f, 0.28f);

        PipePiece piece;
        Transform swirl;
        Text amount, rate;
        Image bg;
        float t, punch;
        long shown;
        bool active;

        public static OutletDisplay Create(PipePiece piece)
        {
            var go = new GameObject("OutletDisplay", typeof(RectTransform));
            go.transform.SetParent(piece.transform, false);
            var d = go.AddComponent<OutletDisplay>();
            d.piece = piece;
            d.swirl = piece.Model.root.Find("Swirl");
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            go.AddComponent<CanvasScaler>().dynamicPixelsPerUnit = 3f;
            var rt = (RectTransform)go.transform;
            rt.sizeDelta = new Vector2(PxW, PxH);
            rt.localScale = Vector3.one * (WorldW / PxW);
            d.bg = Child("BG", rt, Vector2.zero, Vector2.one).gameObject.AddComponent<Image>();
            d.bg.raycastTarget = false;
            d.bg.color = new Color(0.08f, 0.04f, 0.14f, 0.55f);
            d.amount = Popup.MakeText(Child("Amount", rt, new Vector2(0, 0.32f), Vector2.one).gameObject, "DISPOSAL", 54, Holo);
            d.rate = Popup.MakeText(Child("Rate", rt, Vector2.zero, new Vector2(1, 0.36f)).gameObject, "", 28, Holo);
            canvas.enabled = false; // shown once it's installed (LateUpdate)
            return d;
        }

        static RectTransform Child(string name, Transform parent, Vector2 aMin, Vector2 aMax)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var r = (RectTransform)go.transform;
            r.SetParent(parent, false);
            r.anchorMin = aMin; r.anchorMax = aMax;
            r.offsetMin = Vector2.zero; r.offsetMax = Vector2.zero;
            return r;
        }

        /// <summary>Show the running balance (positive = it pays you) and the rate per pipe of what's flowing in.</summary>
        public void Show(float balance, float perPipe, LiquidGrade grade)
        {
            active = true;
            long whole = (long)balance; // toward zero: -$0.50 a pipe shows -$1 after two pipes
            if (whole != shown) { shown = whole; punch = 1f; }
            amount.text = whole > 0 ? $"+${whole:N0}" : whole < 0 ? $"-${-whole:N0}" : "$0";
            amount.color = whole > 0 ? Pay : whole < 0 ? Owe : Holo;
            string r = Mathf.Approximately(perPipe, 0f) ? "FREE" : (perPipe > 0f ? "+" : "-") + Money(Mathf.Abs(perPipe));
            rate.text = $"<color=#{ColorUtility.ToHtmlStringRGB(grade.TextColor)}>{grade.Name}</color>  {r}/pipe";
            rate.supportRichText = true;
        }

        /// <summary>Back to idle (a new round, or the outlet was emptied).</summary>
        public void Clear()
        {
            active = false;
            shown = 0;
            amount.text = "DISPOSAL";
            amount.color = Holo;
            rate.text = "";
        }

        static string Money(float v) => v >= 1f && Mathf.Approximately(v, Mathf.Round(v)) ? $"${v:N0}" : $"${v:0.00}";

        void LateUpdate()
        {
            if (piece == null) { Destroy(gameObject); return; }
            t += Time.deltaTime;
            if (swirl != null) swirl.localRotation = Quaternion.Euler(0f, 0f, -t * (active ? 220f : 60f));
            bool placed = piece.State == PieceState.Placed;
            // only an installed outlet shows its readout
            var cv = GetComponent<Canvas>();
            if (cv != null && cv.enabled != placed) cv.enabled = placed;
            transform.position = piece.transform.position + Vector3.up * (piece.TopHeight + 0.45f + Mathf.Sin(t * 2.2f) * 0.03f);
            var cam = Game.Cam != null ? Game.Cam.Cam : Camera.main;
            if (cam != null) transform.rotation = cam.transform.rotation;
            punch = Mathf.MoveTowards(punch, 0f, Time.deltaTime * 4f);
            float flicker = Random.value < 0.02f ? 0.85f : 1f;
            transform.localScale = Vector3.one * (WorldW / PxW) * (1f + punch * 0.15f) * flicker;
        }
    }
}
