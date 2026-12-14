// 八层怒意：火焰以角色为中心向外涌出，在圆形范围内持续燃烧。
float uTime;
float uDuration = 5.0;
float3 uDarkColor = float3(0.65, 0.06, 0.01);
float3 uLightColor = float3(1.0, 0.72, 0.20);

float Hash(float2 p)
{
    float3 q = frac(float3(p.x, p.y, p.x) * float3(0.1031, 0.1030, 0.0973));
    q += dot(q, q.yzx + 33.33);
    return frac((q.x + q.y) * q.z);
}

float Noise(float2 p)
{
    float2 i = floor(p), f = frac(p);
    f = f * f * (3.0 - 2.0 * f);
    return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), f.x),
                lerp(Hash(i + float2(0, 1)), Hash(i + 1.0), f.x), f.y);
}

float4 ExplosionPS(float4 tint : COLOR0, float2 uv : TEXCOORD0) : COLOR0
{
    float2 p = uv * 2.0 - 1.0;
    float radius = length(p);
    // 方向决定火舌间距，半径决定沿火舌的流动；不需要极角，因此没有接缝。
    float2 outward = p * rsqrt(dot(p, p) + 0.024);
    float rise = smoothstep(0.0, 0.26, uTime);
    float release = smoothstep(max(0.0, uDuration - 0.55), uDuration, uTime);
    // 沿圆周取样，时间只平移流场，避免燃烧到中段时采样半径收缩为零。
    float flow = radius * 4.4 - uTime * 3.4;
    float broad = Noise(outward * 5.5 + float2(flow, -flow * 0.57));
    float tongues = Noise(outward * 12.0 + float2(-flow, flow * 1.45) + broad * 1.8);
    float wisps = Noise(p * float2(15.0, 12.0) + float2(0, uTime * 2.6) + tongues * 1.25);

    float reachable = lerp(0.12, 0.88, rise);
    float edge = reachable + (broad - 0.5) * 0.18 + (tongues - 0.5) * 0.15;
    float burn = 1.0 - smoothstep(edge - 0.055, edge + 0.015, radius);
    float heat = broad * 0.34 + tongues * 0.40 + wisps * 0.26;
    // 内部有高低不一的火舌，外缘的空隙让轮廓一直保持跳动。
    float threshold = lerp(0.25, 0.51, smoothstep(0.42, 0.95, radius));
    float flame = smoothstep(threshold - 0.11, threshold + 0.12, heat);
    float clearCenter = smoothstep(release * 0.80 - 0.22, release * 0.80, radius + broad * 0.10);
    float alpha = burn * flame * clearCenter * (1.0 - release) * smoothstep(0.0, 0.06, uTime);
    alpha *= 1.0 - smoothstep(0.96, 1.0, radius);
    alpha *= lerp(0.28, 1.0, smoothstep(0.0, 0.39, radius) + (1.0 - smoothstep(0.18, 0.48, uTime)) * (1.0 - smoothstep(0.0, 0.39, radius)));
    float3 color = lerp(uDarkColor, uLightColor, smoothstep(0.38, 0.68, heat));
    color = lerp(color, lerp(uLightColor, float3(1, 1, 1), 0.48), smoothstep(0.61, 0.84, heat));
    return float4(color * alpha, alpha) * tint;
}

technique IgniteExplosion
{
    pass Pass0
    {
        PixelShader = compile ps_3_0 ExplosionPS();
    }
}
