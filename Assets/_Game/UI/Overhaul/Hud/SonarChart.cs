using UnityEngine;
using UnityEngine.UI;

namespace Raid.UI
{
    // A rolling, world-aligned sounding grid. Rows are resampled even while stationary:
    // streamed chunks and in-place mesh edits therefore appear without a generation event.
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed partial class SonarChart : MaskableGraphic
    {
        const int Cells = 64;
        [Min(.5f)] public float metresPerCell = 3f;
        [Min(5)] public float range = 68;
        [Tooltip("Blend neighbouring valid soundings for the chart surface. Zero displays raw heights.")]
        [Range(0,1)] public float reliefSmoothing = .62f;
        [Range(128,1024)] public int batchSize = 512;
        [Min(.25f)] public float terrainRefreshSeconds = 1.8f;
        public LayerMask seabedLayers = Physics.DefaultRaycastLayers;
        [Min(10)] public float soundingHeight = 180;
        readonly RaycastHit[] hits = new RaycastHit[32];
        readonly float[] heights = new float[Cells * Cells];
        readonly Vector2Int[] keys = new Vector2Int[Cells * Cells];
        readonly bool[] measured = new bool[Cells * Cells];
        readonly float[] surface = new float[Cells * Cells];
        readonly float[] displayHeights = new float[Cells * Cells];
        readonly Color32[] pixels = new Color32[Cells * Cells];
        Vector2 viewer;
        float heading, playerY;
        float sampledSpacing, sampledHeight, lastSmoothing;
        int sampledMask, heightBand;
        int chartDepth;
        float nextUpload;
        bool dirty;
        Texture2D chart;
        readonly System.Collections.Generic.Dictionary<Collider,bool> chartable = new();
        float nextClassification;

        protected override void OnEnable()
        {
            base.OnEnable();
            if (canvas) canvas.additionalShaderChannels |= AdditionalCanvasShaderChannels.TexCoord1;
        }

        public override Texture mainTexture => chart ? chart : Texture2D.blackTexture;
        public void Invalidate()
        {
            System.Array.Clear(measured,0,measured.Length);
            scanVersion++;
            planned = false;
            hasSamples = false;
            dirty = true;
            nextUpload = 0;
            chartable.Clear();
        }
        public void Navigate(Vector3 position, float yaw, int level)
        {
            if (level != chartDepth || metresPerCell != sampledSpacing || soundingHeight != sampledHeight ||
                seabedLayers.value != sampledMask)
            {
                chartDepth = level;
                sampledSpacing = metresPerCell;
                sampledHeight = soundingHeight;
                sampledMask = seabedLayers.value;
                Invalidate();
            }
            if (!chart)
            {
                chart=new Texture2D(Cells,Cells,TextureFormat.RGBA32,false,true)
                    {name="Live seabed soundings",filterMode=FilterMode.Bilinear,wrapMode=TextureWrapMode.Clamp};
                chart.SetPixels32(pixels); chart.Apply(false); SetMaterialDirty();
            }
            if (Time.unscaledTime >= nextClassification)
            {
                nextClassification=Time.unscaledTime+3;
                chartable.Clear();
            }
            var previousViewer=viewer;
            float previousHeading=heading;
            playerY=position.y;
            int band=Mathf.FloorToInt(playerY/128f);
            if (heightBand!=band || lastSmoothing!=reliefSmoothing)
            {
                heightBand=band;
                lastSmoothing=reliefSmoothing;
                dirty=true;
            }
            viewer=new Vector2(position.x,position.z);
            heading=yaw;
            var center=Vector2Int.RoundToInt(viewer/metresPerCell);
            bool recenter=!planned || Mathf.Abs(center.x-scanCenter.x)>4 || Mathf.Abs(center.y-scanCenter.y)>4;
            if (recenter) Plan(center,false);

            bool milestone=ReceiveBatch();
            if (!inFlight && nextCell==cellCount && Time.unscaledTime>=nextRefresh)
                Plan(scanCenter,true);
            if (!inFlight && nextCell<cellCount) SendBatch();
            if (dirty && hasSamples && (milestone || Time.unscaledTime>=nextUpload))
            {
                nextUpload=Time.unscaledTime+.075f;
                Upload(scanCenter);
                dirty=false;
                SetVerticesDirty();
            }
            else if ((viewer-previousViewer).sqrMagnitude>.000001f || Mathf.Abs(Mathf.DeltaAngle(heading,previousHeading))>.001f)
                SetVerticesDirty();
        }
        static int Index(Vector2Int p) => (p.x & (Cells-1)) + (p.y & (Cells-1))*Cells;
        bool Height(Vector2Int p,out float h)
        {
            int k = Index(p); h = heights[k];
            return measured[k] && keys[k]==p && !float.IsNegativeInfinity(h);
        }
        Vector2 uploadedOrigin;
        void Upload(Vector2Int center)
        {
            var low = center-new Vector2Int(Cells/2,Cells/2);
            for (int y=0;y<Cells;y++) for (int x=0;x<Cells;x++)
            {
                var cell=low+new Vector2Int(x,y);
                int index=Index(cell);
                surface[y*Cells+x]=measured[index] && keys[index]==cell ? heights[index] : PreviewHeight(low,x,y);
            }
            for (int y=0;y<Cells;y++) for (int x=0;x<Cells;x++)
            {
                int i=y*Cells+x;
                float h=surface[i];
                displayHeights[i]=h;
                if (float.IsNegativeInfinity(h)) continue;
                float sum=4*h, weight=4;
                for (int dy=-1; dy<=1; dy++) for (int dx=-1; dx<=1; dx++)
                {
                    if ((dx==0 && dy==0) || x+dx<0 || x+dx>=Cells || y+dy<0 || y+dy>=Cells) continue;
                    float neighbour=surface[i+dy*Cells+dx];
                    if (float.IsNegativeInfinity(neighbour)) continue;
                    int w = dx==0 || dy==0 ? 2 : 1;
                    sum+=w*neighbour;
                    weight+=w;
                }
                displayHeights[i]=Mathf.Lerp(h,sum/weight,reliefSmoothing);
            }
            float baseY = Mathf.Floor(playerY/128f)*128f;
            for (int y=0;y<Cells;y++) for (int x=0;x<Cells;x++)
            {
                int i=y*Cells+x;
                float h=displayHeights[i];
                var sample = new Color32(0,0,128,0);
                if (!float.IsNegativeInfinity(h))
                {
                    float west = x>0 ? displayHeights[i-1] : h;
                    float north = y<Cells-1 ? displayHeights[i+Cells] : h;
                    float slope = (float.IsNegativeInfinity(west) ? 0 : h-west)+(float.IsNegativeInfinity(north) ? 0 : h-north);
                    // Two channels preserve sub-metre contours after bilinear sampling.
                    int encoded = Mathf.RoundToInt(Mathf.Clamp01(.5f+(h-baseY)/1024f)*65535);
                    sample = new Color32((byte)(encoded>>8),(byte)(encoded&255),
                        (byte)Mathf.RoundToInt(Mathf.Clamp01(.5f+slope*.043f)*255),255);
                }
                pixels[y*Cells+x]=sample;
            }
            uploadedOrigin = (Vector2)low * metresPerCell;
            chart.SetPixels32(pixels); chart.Apply(false);
        }
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            float rad=heading*Mathf.Deg2Rad, sn=Mathf.Sin(rad), cs=Mathf.Cos(rad);
            var rect=rectTransform.rect;
            void Vertex(Vector2 d)
            {
                Vector2 world=viewer+range*new Vector2(cs*d.x+sn*d.y,-sn*d.x+cs*d.y);
                Vector2 uv=((world-uploadedOrigin)/metresPerCell+Vector2.one*.5f)/Cells;
                var vertex = UIVertex.simpleVert;
                vertex.position = rect.center + Vector2.Scale(d,rect.size*.5f);
                vertex.color = Color.white;
                vertex.uv0 = uv;
                vertex.uv1 = d;
                mesh.AddVert(vertex);
            }
            Vertex(Vector2.zero);
            for(int i=0;i<=80;i++)
            {
                float a=i*Mathf.PI/40; Vertex(new Vector2(Mathf.Cos(a),Mathf.Sin(a)));
                if(i>0) mesh.AddTriangle(0,i,i+1);
            }
        }
        protected override void OnDestroy() { ReleaseBatches(); if(chart) Destroy(chart); base.OnDestroy(); }
    }
}
