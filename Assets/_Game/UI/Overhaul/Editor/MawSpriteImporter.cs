using UnityEditor;
using UnityEngine;

namespace Raid.UI.Editor
{
    // Remove the faint rectangular matte around the generated line art before Unity builds its mip chain.
    sealed class MawSpriteImporter : AssetPostprocessor
    {
        const string SpritePath = "Assets/_Game/UI/Overhaul/Resources/UiOverhaul/Generated/MawOutline.png";

        public override uint GetVersion() => 1;

        void OnPostprocessTexture(Texture2D texture)
        {
            if (assetPath != SpritePath) return;
            Color32[] pixels = texture.GetPixels32();
            float border = Mathf.Max(2, Mathf.Min(texture.width, texture.height) * .023f);
            for (int y = 0; y < texture.height; y++)
            {
                int vertical = Mathf.Min(y, texture.height - 1 - y);
                for (int x = 0; x < texture.width; x++)
                {
                    int i = y * texture.width + x;
                    int edge = Mathf.Min(vertical, Mathf.Min(x, texture.width - 1 - x));
                    float alpha = pixels[i].a / 255f;
                    float ink = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.08f, .52f, alpha));
                    pixels[i].a = (byte)Mathf.RoundToInt(255f * alpha * ink * Mathf.SmoothStep(0f, 1f, edge / border));
                }
            }
            texture.SetPixels32(pixels);
            texture.Apply(true, false);
        }
    }
}
