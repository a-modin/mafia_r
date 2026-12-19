#ifndef DRIVING_BEACON_OPTICS
#define DRIVING_BEACON_OPTICS

// The cover scatters the beam upward. Keep the flash in phase with the
// reflector's heading even when the camera looks straight down.
float3 BeaconView(float3 world)
{
    return unity_OrthoParams.w > .5 ? UNITY_MATRIX_V[2].xyz : normalize(_WorldSpaceCameraPos - world);
}

float BeaconFacing(float3 eye, float3 axis)
{
    float3 up = UnityObjectToWorldDir(float3(0,1,0));
    float3 horizontal = eye - up * dot(up, eye);
    float3 back = cross(up, UNITY_MATRIX_V[0].xyz);
    if (dot(horizontal, back) < 0) back = -back;
    float weight = smoothstep(.015, .32, length(horizontal));
    float3 direction = lerp(back, horizontal, weight);
    return dot(axis, direction) * rsqrt(max(1e-6, dot(direction,direction)));
}

// Directly overhead both sides scatter into the same cap. Fade their
// displacement to zero so crossing the vertical never swaps bright ends.
float BeaconOffset(float3 eye, float facing)
{
    float height = abs(dot(eye, UnityObjectToWorldDir(float3(0,1,0))));
    return sign(facing) * .078 * (1 - smoothstep(.75, 1, height));
}

float BeaconFlash(float facing)
{
    return smoothstep(.79, .997, abs(facing));
}
#endif
