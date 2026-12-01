using UnityEngine;
using UnityEngine.UI;

namespace Raid.UI
{
    public sealed class SkillSectorButton : Button
    {
        public SkillSectorGraphic Face;
    }

    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class SkillSectorGraphic : MaskableGraphic
    {
        public const int Sectors = SkillTreeDefinition.BranchCount + 1;
        public Vector2 ReticlePoint => Vector2.zero;
        protected override void OnPopulateMesh(VertexHelper mesh) => mesh.Clear();
    }
}
