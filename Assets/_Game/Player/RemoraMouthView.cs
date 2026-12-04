using UnityEngine;
using UnityEngine.UI;

namespace Raid
{
    internal sealed class RemoraMouthView : MaskableGraphic
    {
        const int GumSegments = 64;
        static readonly float[] Radii = { .05f, .31f, .49f, .66f, .81f, .94f, 1.04f, 1.22f, 1.65f };
        static readonly Color32[] Tissue = {
            new(2,1,3,255), new(4,2,5,255), new(10,4,9,255),
            new(37,14,24,255), new(61,23,36,255), new(83,33,42,255),
            new(45,16,29,255), new(16,6,16,255), new(3,2,5,255)
        };
        float progress, closure, opening, nextBreathFrame;
        internal float Closure=>closure;

        internal static RemoraMouthView Attach(Camera eye)
        {
            var canvas = new GameObject("Remora mask", typeof(Canvas)).GetComponent<Canvas>();
            canvas.transform.SetParent(eye.transform, false);
            // Screen Space - Camera depth-tests against the actual gloves. The wrists
            // work in front of this plane while the outside water falls behind it.
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = eye;
            canvas.planeDistance = .30f;
            canvas.sortingOrder = -40;
            var graphic = new GameObject("Jaw and teeth", typeof(RectTransform)).AddComponent<RemoraMouthView>();
            var rect = graphic.rectTransform;
            rect.SetParent(canvas.transform, false);
            rect.anchorMin = rect.offsetMin = rect.offsetMax = Vector2.zero;
            rect.anchorMax = Vector2.one;
            graphic.raycastTarget = false;
            return graphic;
        }

        internal void ClearView()
        {
            progress=closure=0;
            gameObject.SetActive(false);
        }

        internal void Present(bool latched,float dt,DiverTuning tuning)
        {
            if(!latched && progress<=0)return;
            bool settled=latched && progress>=1;
            if(settled && Time.unscaledTime<nextBreathFrame)return;
            float duration=latched?tuning.remoraEnterSeconds:tuning.remoraExitSeconds;
            progress=Mathf.MoveTowards(progress,latched?1:0,Mathf.Min(dt,.1f)/Mathf.Max(.05f,duration));
            if(progress<=0){ClearView();return;}
            if(!gameObject.activeSelf)gameObject.SetActive(true);
            closure=Mathf.SmoothStep(0,1,progress);
            opening=1f+closure*.017f*Mathf.Sin(Time.unscaledTime*7);
            nextBreathFrame=Time.unscaledTime+1f/24;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var rect = rectTransform.rect;
            if(closure<=0)return;
            var centre = rect.center + new Vector2(rect.width*.065f*(1-closure),rect.height*Mathf.Lerp(-.09f,.018f,closure));
            var reach = new Vector2(rect.width*.499f,rect.height*.535f*opening);
            Color32 black = new(2, 1, 3, (byte)(245*closure*closure*closure));
            Add(mesh, new Vector2(rect.xMin, rect.yMin), black);
            Add(mesh, new Vector2(rect.xMax, rect.yMin), black);
            Add(mesh, new Vector2(rect.xMax, rect.yMax), black);
            Add(mesh, new Vector2(rect.xMin, rect.yMax), black);
            mesh.AddTriangle(0, 1, 2);
            mesh.AddTriangle(2, 3, 0);
            AddGums(mesh, centre, reach);
            AddTeeth(mesh, centre, reach, 31, .727f, .75f, false);
            AddTeeth(mesh, centre, reach, 23, 1.015f, 0, true);
        }

        void AddGums(VertexHelper mesh, Vector2 centre, Vector2 reach)
        {
            int first = mesh.currentVertCount;
            for(int row = 0; row < Radii.Length; row++)
            for(int i = 0; i < GumSegments; i++)
            {
                float angle = i * (2 * Mathf.PI / GumSegments);
                float ridge = Mathf.Sin(angle * 17 + row * .78f) * .16f +
                              Mathf.Cos(angle * 9 - row * .64f) * .13f;
                float light = .96f + ridge + Mathf.Sin(angle - .48f) * .17f;
                float offset = .023f * Mathf.Sin(angle * 13 + row * .9f);
                Add(mesh, Point(centre, reach, angle, Radii[row] + offset), Shade(Tissue[row], light));
                if(row == 0)continue;
                int a = first + (row - 1) * GumSegments + i;
                int b = first + (row - 1) * GumSegments + (i + 1) % GumSegments;
                mesh.AddTriangle(a, b, a + GumSegments);
                mesh.AddTriangle(b, b + GumSegments, a + GumSegments);
            }
        }

        void AddTeeth(VertexHelper mesh, Vector2 centre, Vector2 reach, int count,
            float rootRadius, float turn, bool foreground)
        {
            for(int i = 0; i < count; i++)
            {
                float spacing = 2 * Mathf.PI / count;
                float angle = (i + turn + .115f * Mathf.Sin(i * 5.17f)) * spacing;
                float crown = (foreground ? .20f : .109f) + Mathf.Sin(i * 2.89f) * .051f;
                if(foreground && i % 5 == 2)crown += .095f;
                float root = rootRadius + .023f * Mathf.Sin(i * 1.75f);
                float width = spacing * (.31f + .055f * Mathf.Sin(i * 2.6f));
                float curl = spacing * (.17f + .13f * Mathf.Sin(i * 3.46f));
                AddTooth(mesh, centre, reach, angle, root, crown, width, curl, foreground);
            }
        }

        void AddTooth(VertexHelper mesh, Vector2 centre, Vector2 reach, float angle,
            float root, float length, float width, float curl, bool foreground)
        {
            int start = mesh.currentVertCount;
            float lamp = .74f + Mathf.Sin(angle - .5f) * .16f + Mathf.Cos(angle * 2) * .09f;
            if(!foreground)lamp *= .51f;
            var baseTone = Shade(new Color32(99,59,59,255), lamp);
            var enamel = Shade(new Color32(222,200,169,255), lamp);
            var shadow = Shade(new Color32(114,77,73,255), lamp);
            var glint = Shade(new Color32(249,224,192,255), lamp);
            Add(mesh, Point(centre, reach, angle - width, root), baseTone);
            Add(mesh, Point(centre, reach, angle + width, root + .012f), shadow);
            Add(mesh, Point(centre, reach, angle - width * .70f, root - length * .40f), enamel);
            Add(mesh, Point(centre, reach, angle + width * .53f, root - length * .37f), shadow);
            Add(mesh, Point(centre, reach, angle + curl * .18f, root - length * .43f), glint);
            Add(mesh, Point(centre, reach, angle + curl, root - length), enamel);
            mesh.AddTriangle(start, start + 1, start + 4);
            mesh.AddTriangle(start, start + 4, start + 2);
            mesh.AddTriangle(start + 1, start + 3, start + 4);
            mesh.AddTriangle(start + 2, start + 4, start + 5);
            mesh.AddTriangle(start + 3, start + 5, start + 4);
        }

        Vector2 Point(Vector2 centre, Vector2 reach, float angle, float radius)
        {
            float contour = 1 + .043f * Mathf.Cos(3 * angle + .3f) + .031f * Mathf.Sin(7 * angle);
            float aperture=1.62f*(1-closure);
            return centre + new Vector2(Mathf.Cos(angle) * reach.x, Mathf.Sin(angle) * reach.y) * ((radius+aperture)*contour);
        }

        Color32 Shade(Color32 color, float light) =>
            new((byte)Mathf.Clamp(color.r * light, 0, 255), (byte)Mathf.Clamp(color.g * light, 0, 255),
                (byte)Mathf.Clamp(color.b * light, 0, 255), (byte)(255*closure));

        static void Add(VertexHelper mesh, Vector2 point, Color32 color) =>
            mesh.AddVert(point, color, Vector2.zero);
    }
}
