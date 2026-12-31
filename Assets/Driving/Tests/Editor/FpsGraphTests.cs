using NUnit.Framework;

namespace Driving.Tests
{
    public sealed class FpsGraphTests
    {
        [Test]
        public void DipStaysRedUntilItScrollsOutAndFortyIsGreen()
        {
            var graph = new FpsGraph();
            void Sample(int frames)
            {
                for (int i = 0; i < frames; i++) graph.Tick(.1f / frames);
            }
            Sample(3);
            Sample(4);
            var pixels = graph.Rasterize();
            Assert.That(pixels[26 * 120 + 118].r, Is.GreaterThan(pixels[26 * 120 + 118].g));
            Assert.That(pixels[35 * 120 + 119].g, Is.GreaterThan(pixels[35 * 120 + 119].r));
            for (int i = 0; i < 119; i++) Sample(4);
            Assert.That(System.Array.Exists(graph.Rasterize(), c => c.r > c.g), Is.False);
        }
    }
}
