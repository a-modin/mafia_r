Shader "Driving/ModelViewerWire" {
    SubShader {
        Tags { "Queue"="Overlay" "RenderType"="Opaque" }
        Pass {
            ZWrite Off ZTest LEqual Cull Off Offset -1, -1
            Color (0.12, 0.75, 0.95, 1)
        }
    }
}
