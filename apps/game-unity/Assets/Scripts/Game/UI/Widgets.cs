// Reusable UI Toolkit pieces: hearts, counter pass, GPay-style voucher card, small factories.
using System;
using DotBoard.Game.Net;
using UnityEngine;
using UnityEngine.UIElements;

namespace DotBoard.Game.UI
{
    /// <summary>Tiny factory helpers so screens read like layout.</summary>
    public static class Ui
    {
        public static Label Text(string text, params string[] classes)
        {
            var l = new Label(text);
            foreach (var c in classes) l.AddToClassList(c);
            return l;
        }

        public static Button Btn(string text, Action onClick, params string[] classes)
        {
            var b = new Button(() => { Feel.AudioManager.Instance?.Play(Feel.Sfx.Tap); onClick?.Invoke(); }) { text = text };
            foreach (var c in classes) b.AddToClassList(c);
            return b;
        }

        public static VisualElement Box(params string[] classes)
        {
            var v = new VisualElement();
            foreach (var c in classes) v.AddToClassList(c);
            return v;
        }

        public static VisualElement Add(this VisualElement parent, params VisualElement[] children)
        {
            foreach (var c in children) parent.Add(c);
            return parent;
        }

        public static void Show(this VisualElement v, bool on) => v.EnableInClassList("hidden", !on);
    }

    /// <summary>
    /// A life. Full = orange with soft glow and a heartbeat pulse; Used = gold outline;
    /// Crack() plays the losing-a-life animation, then it becomes Used.
    /// </summary>
    public sealed class HeartElement : VisualElement
    {
        static readonly Color Orange = new Color32(0xF2, 0x6A, 0x21, 0xFF);
        static readonly Color Gold = new Color32(0xC9, 0xA1, 0x5A, 0xFF);
        static readonly Color Slate = new Color32(0x1C, 0x25, 0x30, 0xFF);

        bool full = true;
        float crack = -1;   // 0..1 while cracking
        float beat;         // 0..1 heartbeat swell
        readonly IVisualElementScheduledItem tick;
        float t0;

        public bool Full { get => full; set { full = value; crack = -1; MarkDirtyRepaint(); } }

        public HeartElement(bool small = false)
        {
            AddToClassList(small ? "heart-small" : "heart");
            generateVisualContent += Draw;
            t0 = Time.realtimeSinceStartup + UnityEngine.Random.value;
            tick = schedule.Execute(Tick).Every(33);
        }

        public void Crack()
        {
            full = false;
            crack = 0;
            Feel.AudioManager.Instance?.Play(Feel.Sfx.HeartLost);
            Feel.Haptics.Medium();
        }

        void Tick()
        {
            if (crack >= 0)
            {
                crack += 0.033f / 0.7f;
                if (crack >= 1) crack = -1;
                MarkDirtyRepaint();
                return;
            }
            if (!full) return;
            // double "lub-dub" every 1.1 s
            float t = (Time.realtimeSinceStartup - t0) % 1.1f;
            float b = Mathf.Exp(-Mathf.Pow((t - 0.1f) / 0.06f, 2)) + 0.6f * Mathf.Exp(-Mathf.Pow((t - 0.32f) / 0.06f, 2));
            if (Mathf.Abs(b - beat) > 0.01f) { beat = b; MarkDirtyRepaint(); }
        }

        static void HeartPath(Painter2D p, Rect r, float scale)
        {
            Vector2 c = r.center;
            Vector2 P(float x, float y) => c + new Vector2((x - 0.5f) * r.width * scale, (y - 0.55f) * r.height * scale);
            p.BeginPath();
            p.MoveTo(P(0.5f, 0.95f));
            p.BezierCurveTo(P(0.12f, 0.68f), P(-0.02f, 0.38f), P(0.14f, 0.18f));
            p.BezierCurveTo(P(0.3f, 0.0f), P(0.48f, 0.08f), P(0.5f, 0.28f));
            p.BezierCurveTo(P(0.52f, 0.08f), P(0.7f, 0.0f), P(0.86f, 0.18f));
            p.BezierCurveTo(P(1.02f, 0.38f), P(0.88f, 0.68f), P(0.5f, 0.95f));
            p.ClosePath();
        }

        void Draw(MeshGenerationContext ctx)
        {
            var p = ctx.painter2D;
            var r = contentRect;
            if (r.width < 1) return;

            if (crack >= 0)
            {
                float k = crack;
                // fading orange heart that shakes, with a widening crack, settling to the outline
                float shake = Mathf.Sin(k * 60f) * (1 - k) * 4f;
                var rr = new Rect(r.x + shake, r.y, r.width, r.height);
                p.fillColor = new Color(Orange.r, Orange.g, Orange.b, 1 - k);
                HeartPath(p, rr, 0.82f);
                p.Fill();
                p.strokeColor = Slate;
                p.lineWidth = 3 + 7 * k;
                p.BeginPath();
                Vector2 o = rr.center;
                float w = rr.width * 0.82f, h = rr.height * 0.82f;
                p.MoveTo(o + new Vector2(0, -h * 0.3f));
                p.LineTo(o + new Vector2(-w * 0.08f, -h * 0.1f));
                p.LineTo(o + new Vector2(w * 0.07f, h * 0.06f));
                p.LineTo(o + new Vector2(-w * 0.05f, h * 0.22f));
                p.LineTo(o + new Vector2(0, h * 0.4f));
                p.Stroke();
                p.strokeColor = new Color(Gold.r, Gold.g, Gold.b, k);
                p.lineWidth = 6;
                HeartPath(p, r, 0.82f);
                p.Stroke();
                return;
            }

            if (full)
            {
                p.fillColor = new Color(Orange.r, Orange.g, Orange.b, 0.18f + 0.12f * beat); // glow
                HeartPath(p, r, 0.98f + 0.06f * beat);
                p.Fill();
                p.fillColor = Orange;
                HeartPath(p, r, 0.8f + 0.05f * beat);
                p.Fill();
                p.fillColor = new Color(1, 1, 1, 0.25f); // shine
                p.BeginPath();
                p.Arc(r.center + new Vector2(-r.width * 0.17f, -r.height * 0.16f), r.width * 0.07f, 0, 360);
                p.Fill();
            }
            else
            {
                p.strokeColor = Gold;
                p.lineWidth = 6;
                HeartPath(p, r, 0.8f);
                p.Stroke();
            }
        }
    }

    /// <summary>Shop price rule, for display only (the server decides the real voucher):
    /// every shawarma in the best run = ₹1 off the ₹99 shawarma; 99 = free.</summary>
    public static class Price
    {
        public const int Full = 99;
        public static int Off(int shawarmas) => Math.Min(Math.Max(0, shawarmas), Full);
        public static int Pay(int shawarmas) => Full - Off(shawarmas);
    }

    /// <summary>The customer's phone number, for the counter pass. Set when "today" loads.</summary>
    public static class Me
    {
        public static string Phone;
        public static string PrettyPhone => string.IsNullOrEmpty(Phone) || Phone.Length != 10 ? Phone ?? "" : Phone.Substring(0, 5) + " " + Phone.Substring(5);
    }

    /// <summary>
    /// What the customer shows at the counter (no QR: staff search the phone number in the
    /// admin panel). Big code to match and a ticking clock so a screenshot of someone else's pass
    /// is easy to spot. The phone number is NOT shown: the customer has to say the number they
    /// signed in with (a made-up number is no use to someone who cannot remember it).
    /// </summary>
    public sealed class CounterPass : VisualElement
    {
        readonly Label reward, pay, code, clock, hint;
        readonly VisualElement dot;
        bool blink;

        public CounterPass()
        {
            AddToClassList("pass");
            Add(reward = Ui.Text("", "pass-reward", "center-text", "wrap"));
            Add(pay = Ui.Text("", "pass-pay", "center-text", "wrap"));
            var c = Ui.Box("pass-code-box");
            c.Add(Ui.Text("CODE", "pass-code-label"));
            c.Add(code = Ui.Text("", "pass-code"));
            Add(c);
            Add(hint = Ui.Text("", "pass-hint", "center-text", "wrap"));
            var live = Ui.Box("row", "pass-live");
            live.Add(dot = Ui.Box("pass-dot"));
            live.Add(clock = Ui.Text("", "pass-clock"));
            Add(live);
            schedule.Execute(Tick).Every(500);
        }

        public void Bind(VoucherDto v)
        {
            reward.text = v?.reward ?? "";
            pay.text = v?.pay != null ? Loc.F("pass.pay", v.pay.Value) : "";
            pay.Show(v?.pay != null && v.pay.Value > 0);
            code.text = "#" + (v?.code ?? "----");
            hint.text = Loc.T("pass.hint");
            Tick();
        }

        void Tick()
        {
            clock.text = DateTime.Now.ToString("h:mm:ss tt");
            blink = !blink;
            dot.EnableInClassList("off", blink);
        }
    }

    /// <summary>GPay-style voucher card. Expired = greyed with an EXPIRED stamp.</summary>
    public sealed class VoucherCard : VisualElement
    {
        public readonly VoucherDto Voucher;
        readonly Label expiry;

        public VoucherCard(VoucherDto v, Action<VoucherDto> onTap)
        {
            Voucher = v;
            AddToClassList("voucher");
            if (v.kind == "weekly") AddToClassList("weekly");
            if (v.status != "active") AddToClassList(v.status);

            if (!string.IsNullOrEmpty(v.code)) Add(Ui.Text("#" + v.code, "voucher-code"));
            this.Add(
                Ui.Text(Reward(v), "voucher-reward"),
                Ui.Text(Meta(v), "voucher-meta"),
                expiry = Ui.Text("", "voucher-meta"));

            if (v.kind == "weekly" && v.items != null && v.status == "active")
                Add(Ui.Text(Loc.F("voucher.pick", string.Join(", ", v.items)), "voucher-meta", "tiny"));

            if (v.status == "expired") Add(Ui.Text(Loc.T("voucher.expired"), "stamp"));
            else if (v.status == "redeemed") Add(Ui.Text(Loc.T("voucher.redeemed"), "stamp", "redeemed"));

            if (v.status == "active" && onTap != null) RegisterCallback<ClickEvent>(_ => onTap(v));
            UpdateExpiry();
            schedule.Execute(UpdateExpiry).Every(1000);
        }

        public static string Reward(VoucherDto v) => v.reward ?? "";

        static string Meta(VoucherDto v)
        {
            if (v.kind == "weekly") return Loc.F("voucher.weekly", v.rank ?? 0);
            return Loc.F("voucher.score", v.score ?? 0, v.day);
        }

        void UpdateExpiry()
        {
            var v = Voucher;
            if (v.status == "active")
            {
                var left = v.expiresAt.ToUniversalTime() - DateTime.UtcNow;
                expiry.text = Loc.F("voucher.expiresin", Loc.Countdown(left));
                if (left <= TimeSpan.Zero && !ClassListContains("expired"))
                {
                    AddToClassList("expired");
                    Add(Ui.Text(Loc.T("voucher.expired"), "stamp"));
                }
            }
            else if (v.status == "redeemed" && v.redeemedAt.HasValue)
                expiry.text = Loc.F("voucher.usedon", v.redeemedAt.Value.ToLocalTime().ToString("d MMM, h:mm tt")) + (string.IsNullOrEmpty(v.redeemedItem) ? "" : " · " + v.redeemedItem);
            else
                expiry.text = v.expiresAt.ToLocalTime().ToString("d MMM, h:mm tt");
        }
    }

    /// <summary>The brand's gold line-art shawarma (from the shop banner): wrap, cross-hatch, steam, orange dot.
    /// Drawn on a 54 x 78 grid scaled to the element's size.</summary>
    public sealed class ShawarmaIcon : VisualElement
    {
        static readonly Color Gold = new Color32(0xC9, 0xA1, 0x5A, 0xFF);
        static readonly Color Orange = new Color32(0xF2, 0x6A, 0x21, 0xFF);

        static Texture2D logo;
        static bool looked;

        /// <summary>The wrap from the shop banner (Resources/UI/logo_wrap.png); line-art fallback if missing.</summary>
        public ShawarmaIcon(string cls = "shawarma-icon")
        {
            AddToClassList(cls);
            pickingMode = PickingMode.Ignore;
            if (!looked) { logo = Resources.Load<Texture2D>("UI/logo_wrap"); looked = true; }
            if (logo != null)
            {
                style.backgroundImage = new StyleBackground(logo);
                style.backgroundSize = new BackgroundSize(BackgroundSizeType.Contain);
            }
            else generateVisualContent += Draw;
        }

        void Draw(MeshGenerationContext ctx)
        {
            var r = contentRect;
            float s = Mathf.Min(r.width / 54f, r.height / 78f);
            if (s <= 0) return;
            Vector2 o = new Vector2(r.x + (r.width - 54 * s) / 2, r.y + (r.height - 78 * s) / 2);
            Vector2 P(float x, float y) => o + new Vector2(x, y) * s;
            var p = ctx.painter2D;
            p.strokeColor = Gold;
            p.lineWidth = Mathf.Max(1f, 1.7f * s);
            p.lineCap = LineCap.Round;
            p.lineJoin = LineJoin.Round;

            void Curve(float x0, float y0, float x1, float y1, float x2, float y2, float x3, float y3)
            { p.BeginPath(); p.MoveTo(P(x0, y0)); p.BezierCurveTo(P(x1, y1), P(x2, y2), P(x3, y3)); p.Stroke(); }
            void Line(float x0, float y0, float x1, float y1)
            { p.BeginPath(); p.MoveTo(P(x0, y0)); p.LineTo(P(x1, y1)); p.Stroke(); }

            Curve(21, 13, 18, 9, 24, 7, 21, 2);        // steam
            Curve(30, 13, 27, 9, 33, 7, 30, 2);
            p.BeginPath();                              // filling: three soft bumps over the top
            p.MoveTo(P(8, 28));
            p.BezierCurveTo(P(8, 20), P(17, 17), P(19, 22));
            p.BezierCurveTo(P(21, 15), P(33, 15), P(35, 22));
            p.BezierCurveTo(P(37, 17), P(46, 20), P(46, 28));
            p.Stroke();
            p.BeginPath();                              // the cone of the wrap
            p.MoveTo(P(8, 28));
            p.BezierCurveTo(P(9, 46), P(19, 66), P(27, 76));
            p.BezierCurveTo(P(35, 66), P(45, 46), P(46, 28));
            p.Stroke();
            Curve(9, 38, 20, 33, 34, 31, 45, 34);      // paper edge, slanted
            Line(15, 46, 33, 66); Line(22, 40, 39, 57); Line(31, 37, 43, 48);   // cross-hatch on the paper
            Line(13, 52, 30, 36); Line(19, 62, 39, 40); Line(26, 70, 42, 50);
            p.BeginPath(); p.Arc(P(27, 54), 5.5f * s, 0, 360); p.fillColor = Orange; p.Fill(); p.Stroke();
        }
    }

    /// <summary>The menu's window onto the 3D street: paints stone colour everywhere except a rounded
    /// hole, then a gold hairline round the hole. The street (camera) shows through the hole.</summary>
    public sealed class StreetWindow : VisualElement
    {
        static readonly Color Stone = new Color32(0x17, 0x1E, 0x27, 0xFF);
        static readonly Color Gold = new Color32(0xC9, 0xA1, 0x5A, 0xFF);
        public float inset = 36f, radius = 44f, line = 2.5f;

        public StreetWindow()
        {
            AddToClassList("street-window");
            pickingMode = PickingMode.Ignore;
            generateVisualContent += Draw;
        }

        void RoundRect(Painter2D p, Rect r, float rad)
        {
            p.MoveTo(new Vector2(r.xMin + rad, r.yMin));
            p.ArcTo(new Vector2(r.xMax, r.yMin), new Vector2(r.xMax, r.yMax), rad);
            p.ArcTo(new Vector2(r.xMax, r.yMax), new Vector2(r.xMin, r.yMax), rad);
            p.ArcTo(new Vector2(r.xMin, r.yMax), new Vector2(r.xMin, r.yMin), rad);
            p.ArcTo(new Vector2(r.xMin, r.yMin), new Vector2(r.xMax, r.yMin), rad);
            p.ClosePath();
        }

        void Draw(MeshGenerationContext ctx)
        {
            var r = contentRect;
            if (r.width <= 2 * inset || r.height <= 2) return;
            var hole = new Rect(r.x + inset, r.y, r.width - 2 * inset, r.height);
            var p = ctx.painter2D;
            p.fillColor = Stone;
            p.BeginPath();
            p.MoveTo(new Vector2(r.xMin, r.yMin)); p.LineTo(new Vector2(r.xMax, r.yMin));
            p.LineTo(new Vector2(r.xMax, r.yMax)); p.LineTo(new Vector2(r.xMin, r.yMax)); p.ClosePath();
            RoundRect(p, hole, radius);
            p.Fill(FillRule.OddEven);
            p.strokeColor = Gold;
            p.lineWidth = line;
            p.BeginPath();
            RoundRect(p, new Rect(hole.x + line / 2, hole.y + line / 2, hole.width - line, hole.height - line), radius - line / 2);
            p.Stroke();
        }
    }

    /// <summary>"Dot Board" lockup: white bold type with the o in orange (like the shop sign).
    /// The o is the font's own letter, so it always sits on the line with the D and t
    /// (a separate drawn ring needed hand-tuned offsets and hung below the line on phones).</summary>
    public sealed class BrandLogo : VisualElement
    {
        public BrandLogo(bool big = false)
        {
            AddToClassList("brand-logo");
            if (big) AddToClassList("big-logo");
            pickingMode = PickingMode.Ignore;
            var word = Ui.Text("D<color=#F26A21>o</color>t Board", "brand-word");
            word.enableRichText = true;
            Add(word);
        }
    }
}
