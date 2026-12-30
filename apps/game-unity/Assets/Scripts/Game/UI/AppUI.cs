// Hosts every screen on one UIDocument and switches between them.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.TextCore.Text;
using UnityEngine.UIElements;

namespace DotBoard.Game.UI
{
    [RequireComponent(typeof(UIDocument))]
    public sealed class AppUI : MonoBehaviour
    {
        public LoginScreen Login { get; private set; }
        public HomeScreen Home { get; private set; }
        public HudScreen Hud { get; private set; }
        public RunOverScreen RunOver { get; private set; }
        public ResultScreen Result { get; private set; }
        public WalletScreen Wallet { get; private set; }
        public RankScreen Rank { get; private set; }
        public Overlay Overlay { get; private set; }
        public AppScreen Current { get; private set; }

        [Tooltip("Used if the UI Document lost its Panel Settings (then nothing would be drawn).")]
        public PanelSettings panelSettings;

        readonly List<AppScreen> screens = new List<AppScreen>();

        public void Build(string serverUrl, bool allowServerEdit)
        {
            var doc = GetComponent<UIDocument>();
            if (doc.panelSettings == null)
            {
                if (panelSettings != null) doc.panelSettings = panelSettings;
                else Debug.LogError("[Dot Board] UI Document has no Panel Settings: run Dot Board > Build Game Scene.");
            }
            var root = doc.rootVisualElement;
            if (root == null) { Debug.LogError("[Dot Board] UI Document has no root (Panel Settings missing)."); return; }
            root.Clear();
            var sheet = Resources.Load<StyleSheet>("UI/DotBoard");
            if (sheet != null) root.styleSheets.Add(sheet);
            else Debug.LogWarning("[Dot Board] Resources/UI/DotBoard.uss missing");

            // Advanced text = HarfBuzz shaping, needed for Tamil letters to join correctly.
            root.style.unityTextGenerator = TextGeneratorType.Advanced;
            var font = Resources.Load<FontAsset>("UI/Fonts/Outfit-Regular");
            if (font != null) root.style.unityFontDefinition = new StyleFontDefinition(FontDefinition.FromSDFFont(font));
            root.style.flexGrow = 1;

            screens.Clear();
            screens.Add(Login = new LoginScreen(serverUrl, allowServerEdit));
            screens.Add(Home = new HomeScreen());
            screens.Add(Hud = new HudScreen());
            screens.Add(RunOver = new RunOverScreen());
            screens.Add(Result = new ResultScreen());
            screens.Add(Wallet = new WalletScreen());
            screens.Add(Rank = new RankScreen());
            foreach (var s in screens) root.Add(s);
            root.Add(Overlay = new Overlay());

            root.EnableInClassList("lang-ta", Loc.Tamil);
            Loc.Changed -= Relabel;
            Loc.Changed += Relabel;
        }

        void OnDestroy() => Loc.Changed -= Relabel;

        void Relabel()
        {
            GetComponent<UIDocument>().rootVisualElement?.EnableInClassList("lang-ta", Loc.Tamil);
            foreach (var s in screens) s.Relabel();
        }

        // Back history (like Instagram): Home is the root. Opening Rank / Wallet / Result from Home or from
        // another of those pages remembers where you came from; the phone's back button goes there.
        readonly System.Collections.Generic.List<AppScreen> history = new System.Collections.Generic.List<AppScreen>();
        bool IsPage(AppScreen s) => s == Rank || s == Wallet || s == Result;

        public void Show(AppScreen s)
        {
            if (s == null || s == Home || s == Login || s == Hud) history.Clear();
            else if (IsPage(s) && s != Current && (Current == Home || IsPage(Current)))
            {
                history.Remove(s);                      // no loops: Rank -> Wallet -> Rank keeps one Rank
                history.Add(Current);
            }
            // leaving the sign-in page: drop the text box focus, and on the web switch the phone keyboard
            // off (else every touch in the game asks for it again)
            if (s != Login && Current == Login) Login.focusController?.focusedElement?.Blur();
            Net.WebPage.Keyboard(s == Login);
            Current = s;
            foreach (var x in screens) x.SetShown(x == s);
        }

        /// <summary>The page to go back to (null = go Home).</summary>
        public AppScreen PopBack()
        {
            if (history.Count == 0) return null;
            var prev = history[history.Count - 1];
            history.RemoveAt(history.Count - 1);
            return prev == Home ? null : prev;
        }
    }
}
