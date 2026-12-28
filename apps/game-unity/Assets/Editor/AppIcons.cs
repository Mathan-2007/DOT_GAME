// Android launcher icons from Assets/Art (made by Tools~/make_icon.py): adaptive icon =
// AppIconBack.png behind AppIconFore.png; AppIcon.png = the default icon. Without these Android shows Unity's logo.
using UnityEditor;
using UnityEditor.Android;
using UnityEditor.Build;
using UnityEngine;

namespace DotBoard.EditorTools
{
    public static class AppIcons
    {
        public static void Apply()
        {
            var icon = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Art/AppIcon.png");
            var back = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Art/AppIconBack.png");
            var fore = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Art/AppIconFore.png");
            if (icon == null) { Debug.LogWarning("AppIcons: Assets/Art/AppIcon.png missing"); return; }
            var android = NamedBuildTarget.Android;
            PlayerSettings.SetIcons(NamedBuildTarget.Unknown, new[] { icon }, IconKind.Any);
            // Unity 6.7 builds adaptive icons only (layers: background, foreground, monochrome)
            if (back != null && fore != null) Set(android, AndroidPlatformIconKind.Adaptive, back, fore, fore);
            else Set(android, AndroidPlatformIconKind.Adaptive, icon, icon, icon);
            AssetDatabase.SaveAssets();
        }

        static void Set(NamedBuildTarget t, PlatformIconKind kind, params Texture2D[] layers)
        {
            var icons = PlayerSettings.GetPlatformIcons(t, kind);
            foreach (var i in icons)
            {
                var use = new Texture2D[Mathf.Min(layers.Length, i.maxLayerCount)];
                System.Array.Copy(layers, use, use.Length);
                i.SetTextures(use);
            }
            PlayerSettings.SetPlatformIcons(t, kind, icons);
        }
    }
}
