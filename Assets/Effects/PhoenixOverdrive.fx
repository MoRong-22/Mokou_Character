float uTime;
float uStrength;
float uAspect;
float3 uDarkColor;
float3 uLightColor;

// 镜头边缘的焦黑与火舌；火焰沿四边流动，无需读取场景纹理。
float4 ScreenEdgePS(float2 uv : TEXCOORD0, float4 tint : COLOR0) : COLOR0
{
    float2 d = min(uv, 1.0 - uv);
    d.x *= uAspect;
    float inward = min(d.x, d.y);
    float along = d.x < d.y ? uv.y : uv.x * uAspect;
    float broad = sin(along * 32.0 + uTime * 16.0 + sin(along * 9.0 - uTime * 5.0) * 1.8);
    float fine = sin(along * 103.0 - uTime * 21.0 + sin(inward * 96.0 + uTime * 9.0) * 1.1);
    float edge = (0.046 + 0.020 * broad + 0.010 * fine) * uStrength;
    float charcoal = 1.0 - smoothstep(edge - 0.018, edge + 0.005, inward);
    float flame = (1.0 - smoothstep(0.002, 0.038, abs(inward - edge)))
                * smoothstep(-0.65, 0.65, broad * 0.65 + fine * 0.35);
    float flicker = 0.52 + fine * 0.22;
    float3 fire = lerp(uDarkColor, uLightColor, flicker) * flame;
    float alpha = saturate(charcoal * 0.97 + flame * 0.72) * uStrength;
    float3 color = saturate(fire * (1.0 - charcoal * 0.72));
    return float4(color * alpha, alpha) * tint;
}

// 炸气外圈从风眼迅速向外推开，内外边沿断续发亮。
float4 BurstPS(float2 uv : TEXCOORD0, float4 tint : COLOR0) : COLOR0
{
    float2 p = uv * 2.0 - 1.0;
    float radius = length(p);
    float2 outward = p / max(radius, 0.01);
    float phase = saturate(uTime);
    float push = phase * (2.0 - phase);
    float wobble = sin(dot(outward, float2(12.0, 17.0)) + phase * 7.0) * 0.029;
    float front = 0.12 + push * 0.78;
    float dist = radius - front + wobble;
    float shell = 1.0 - smoothstep(0.01, 0.075, abs(dist));
    float fine = sin(dot(outward, float2(47.0, 61.0)) - phase * 16.0);
    float filament = 1.0 - smoothstep(0.004, 0.024, abs(dist + fine * 0.018));
    float alpha = saturate(shell * 0.40 + filament * 0.64) * (1.0 - smoothstep(0.20, 1.0, phase));
    float3 color = lerp(uDarkColor, lerp(uLightColor, float3(1.0, 0.96, 0.86), 0.50), filament);
    return float4(color * alpha, alpha) * tint;
}

technique ScreenEdge
{
    pass Pass0 { PixelShader = compile ps_3_0 ScreenEdgePS(); }
}
technique Burst
{
    pass Pass0 { PixelShader = compile ps_3_0 BurstPS(); }
}
