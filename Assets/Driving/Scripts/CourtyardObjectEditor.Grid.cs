using UnityEngine;

namespace Driving
{
    public sealed partial class CourtyardObjectEditor
    {
        internal const float GridStep = .5f;
        internal bool GridVisible, GridSnap;
        Material gridMaterial;

        internal Vector2 SnapPoint(Vector2 point) => GridSnap
            ? new Vector2(Mathf.Round(point.x / GridStep), Mathf.Round(point.y / GridStep)) * GridStep
            : point;

        internal Vector3 SnapPoint(Vector3 point)
        {
            var snapped = SnapPoint(new Vector2(point.x, point.z));
            return new Vector3(snapped.x, point.y, snapped.y);
        }

        internal void DrawWorldGrid(Camera camera)
        {
            if (!GridVisible || !SceneModeSwitch.InterfaceVisible ||
                !(camera == view && MenuOpen || streets && streets.enabled && camera == streets.view)) return;
            if (!gridMaterial)
            {
                gridMaterial = new Material(Resources.Load<Shader>("CityGrid")) { hideFlags = HideFlags.HideAndDontSave };
                gridMaterial.SetFloat("_Step", GridStep);
            }
            if (!gridMaterial.SetPass(0)) return;
            var center = camera.transform.position;
            float radius = camera.farClipPlane * 2;
            // Keep one horizontal work plane above the snow, even over packed tracks.
            float y = .04f;
            if (streets)
            {
                if (streets.Banks && streets.Banks.HasStreetSnow) y += (streets.plan.groundSnowCm + streets.plan.snowReliefCm) * .01f;
            }
            else if (DeformableSnow.Active) y += DeformableSnow.Active.SnowHeight;
            GL.Begin(GL.QUADS);
            GL.Vertex3(center.x - radius, y, center.z - radius);
            GL.Vertex3(center.x + radius, y, center.z - radius);
            GL.Vertex3(center.x + radius, y, center.z + radius);
            GL.Vertex3(center.x - radius, y, center.z + radius);
            GL.End();
        }
    }
}
