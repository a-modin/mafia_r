using NUnit.Framework;
using UnityEngine;
using System;

namespace Driving.Tests
{
    public class ModelViewerTests
    {
        [Test] public void CameraDistanceFitsTallAndWideModels()
        {
            var type = Type.GetType("Driving.ModelViewer, Assembly-CSharp");
            Assert.That(type, Is.Not.Null, "Model viewer must exist");
            var fit = type.GetMethod("FitDistance");
            Assert.That(fit, Is.Not.Null);
            float tall = (float)fit.Invoke(null, new object[] { new Vector3(1, 10, 1), 60f, 1f });
            float wide = (float)fit.Invoke(null, new object[] { new Vector3(10, 1, 1), 60f, 1f });
            Assert.That(tall, Is.GreaterThan(8f));
            Assert.That(wide, Is.GreaterThan(8f));
        }
    }
}
