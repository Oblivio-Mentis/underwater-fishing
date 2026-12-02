using UnityEditor;
using UnityEngine;
using System.IO;

namespace Raid.UI.Editor
{
    // One small periodic volume shared by all three depths in the painting.
    public static class KrakenMistVolume
    {
        const int Size = 64;
        const string Art = "Assets/_Game/UI/Overhaul/Menu/Art/";
        const string Path = Art + "SeaMist.asset";
        const string ShelterPath = Art + "MistShelter.asset";

        static Texture2D BakeShelter()
        {
            const int width = 240, height = 135;
            var composition = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/UI/Overhaul/Prefabs/MenuView.prefab")
                .GetComponentInChildren<KrakenComposition>(true);
            Vector2 size = composition.painting.rect.size;
            var cover = new float[width*height];
            foreach (var plate in composition.plates)
            {
                if (!(plate.graphic is KrakenArmGraphic) && plate.graphic.name != "Mantle") continue;
                var rect = plate.graphic.rectTransform;
                Vector2 min = rect.anchoredPosition + rect.rect.min - composition.painting.rect.min;
                var paint = new Texture2D(2,2);
                ImageConversion.LoadImage(paint, File.ReadAllBytes(AssetDatabase.GetAssetPath(plate.graphic.texture)));
                for (int y=0; y<height; y++)
                for (int x=0; x<width; x++)
                {
                    float u = ((x+.5f)*size.x/width-min.x)/rect.rect.width;
                    float v = ((y+.5f)*size.y/height-min.y)/rect.rect.height;
                    if (u<=0 || u>=1 || v<=0 || v>=1) continue;
                    int i = y*width+x;
                    cover[i] = Mathf.Max(cover[i], paint.GetPixelBilinear(u,v).a);
                }
                Object.DestroyImmediate(paint);
            }
            // Integrate over a cone toward the painted surface. Farther water receives a wider penumbra.
            float Occlusion(int x, int y, float reach)
            {
                float sum=0;
                for (int k=1; k<=10; k++)
                for (int side=-2; side<=2; side++)
                {
                    float distance=reach*k/10;
                    int sx=Mathf.RoundToInt(x+distance*(.43f+side*.17f));
                    int sy=Mathf.RoundToInt(y+distance*(1-side*.06f));
                    if (sx>=0 && sx<width && sy>=0 && sy<height) sum+=cover[sy*width+sx];
                }
                return sum/50;
            }
            var pixels = new Color32[cover.Length];
            for (int y=0; y<height; y++)
            for (int x=0; x<width; x++)
                pixels[y*width+x]=new Color(Occlusion(x,y,24),Occlusion(x,y,15),Occlusion(x,y,9),1);
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(ShelterPath);
            bool create = !tex;
            if (create) tex = new Texture2D(width,height,TextureFormat.RGBA32,false,true);
            tex.name="MistShelter";
            tex.filterMode=FilterMode.Bilinear;
            tex.wrapMode=TextureWrapMode.Clamp;
            tex.SetPixels32(pixels);
            tex.Apply(false);
            if (create) AssetDatabase.CreateAsset(tex,ShelterPath);
            EditorUtility.SetDirty(tex);
            AssetDatabase.SaveAssets();
            if (create) AssetDatabase.ImportAsset(ShelterPath, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
            return AssetDatabase.LoadAssetAtPath<Texture2D>(ShelterPath);
        }

        static float Corner(int x, int y, int z, int cells)
        {
            uint bits = unchecked((uint)((x & (cells-1)) * 73856093 ^ (y & (cells-1)) * 19349663 ^ (z & (cells-1)) * 83492791));
            bits ^= bits >> 16;
            bits = unchecked(bits * 2246822519u);
            bits ^= bits >> 13;
            return (bits & 65535) / 65535f;
        }

        static float Fade(float f) => f*f*f*(f*(f*6-15)+10);

        static float Noise(Vector3 p, int cells)
        {
            p *= cells;
            int x = Mathf.FloorToInt(p.x), y = Mathf.FloorToInt(p.y), z = Mathf.FloorToInt(p.z);
            float u = Fade(p.x-x), v = Fade(p.y-y), w = Fade(p.z-z);
            float Slice(int k) => Mathf.Lerp(
                Mathf.Lerp(Corner(x,y,k,cells), Corner(x+1,y,k,cells), u),
                Mathf.Lerp(Corner(x,y+1,k,cells), Corner(x+1,y+1,k,cells), u), v);
            return Mathf.Lerp(Slice(z), Slice(z+1), w);
        }

        static int Index(int x, int y, int z) => (x & (Size-1)) + Size * ((y & (Size-1)) + Size * (z & (Size-1)));

        [MenuItem("RAID/UI/Bake Kraken sea mist")]
        public static void Bake()
        {
            var density = new float[Size*Size*Size];
            for (int z=0; z<Size; z++)
            for (int y=0; y<Size; y++)
            for (int x=0; x<Size; x++)
            {
                Vector3 p = new Vector3(x,y,z) / Size;
                Vector3 warp = new(Noise(p, 2), Noise(p + new Vector3(.42f,.17f,.71f), 2), Noise(p + new Vector3(.29f,.63f,.31f), 2));
                p += .28f * warp;
                float coarse = Noise(p, 4);
                float small = Noise(p + .045f*warp, 8);
                float detail = Noise(p, 16);
                float body = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.36f,.79f,.58f*coarse+.31f*small+.11f*detail));
                float fold = Mathf.Max(0, 1 - 4.7f*Mathf.Abs(coarse + .22f*(small-.5f) - .52f));
                density[Index(x,y,z)] = Mathf.Clamp01(body*.84f + fold*fold*.24f);
            }

            var pixels = new Color32[density.Length];
            for (int z=0; z<Size; z++)
            for (int y=0; y<Size; y++)
            for (int x=0; x<Size; x++)
            {
                int i = Index(x,y,z);
                // Optical depth from each voxel toward the turquoise surface light.
                float shadow = 0;
                for (int k=1; k<=8; k++)
                    shadow += density[Index(x+k, y+2*k, z-k)];
                float direct = Mathf.Exp(-shadow*.39f);
                pixels[i] = new Color(density[i], direct, 0, 1);
            }

            var volume = AssetDatabase.LoadAssetAtPath<Texture3D>(Path);
            bool create = !volume;
            if (create) volume = new Texture3D(Size, Size, Size, TextureFormat.RGBA32, false);
            volume.name = "SeaMist";
            volume.filterMode = FilterMode.Bilinear;
            volume.wrapMode = TextureWrapMode.Repeat;
            volume.SetPixels32(pixels);
            volume.Apply(false);
            if (create) AssetDatabase.CreateAsset(volume, Path);
            EditorUtility.SetDirty(volume);
            AssetDatabase.SaveAssets();
            if (create) AssetDatabase.ImportAsset(Path, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
            var shelter = BakeShelter();
            var material = AssetDatabase.LoadAssetAtPath<Material>(Art + "WaterVeil.mat");
            material.SetTexture("_Shelter", shelter);
            material.SetTexture("_SeaMist", AssetDatabase.LoadAssetAtPath<Texture3D>(Path));
            EditorUtility.SetDirty(material);
            AssetDatabase.SaveAssets();
        }
    }
}
