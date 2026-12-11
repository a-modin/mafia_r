using UnityEngine;

namespace Driving
{
    public sealed partial class DeformableSnow
    {
        internal float FootstepDepthAt(Vector3 contact)
        {
            // Include terrain edits, ploughed snow and tyre compaction. Exclude the
            // current leg's sweep: it cuts its own groove before the boot lands.
            float top = VehicleSurfaceY(new Vector2(contact.x, contact.z));
            float layer = Mathf.Max(0f, top - VisualBaseHeight(contact.x, contact.z));
            float compression = SampleDepth(contact);
            float depth = Mathf.Max(0f, layer - compression);
            // Tyres compress snow to its residual skin; they do not expose asphalt.
            // A terrain edit that actually clears snow has no original layer here.
            return layer >= .006f && compression > 0f ? Mathf.Max(.006f, depth) : depth;
        }
    }
}
