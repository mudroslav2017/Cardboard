#ifndef CARDBOARD_WET_PATCH_INCLUDED
#define CARDBOARD_WET_PATCH_INCLUDED
float4 _CardboardWetSpot;
float _CardboardWetAmount;

half3 CardboardWetTint(float3 worldPosition)
{
    if (_CardboardWetAmount <= 0.001) return half3(1, 1, 1);
    float3 relative = worldPosition - _CardboardWetSpot.xyz;
    float grain = sin(relative.x * 47 + relative.y * 59) * sin(relative.y * 71 + relative.z * 41);
    float dist = length(relative) + grain * 0.055;
    float radius = _CardboardWetSpot.w;
    half amount = (1 - smoothstep(max(0, radius - 0.18), radius + 0.05, dist)) * _CardboardWetAmount;
    return lerp(half3(1, 1, 1), half3(0.39, 0.34, 0.30), amount);
}
#endif
