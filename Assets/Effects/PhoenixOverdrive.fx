float uTime;
float uStrength;
float uAspect;
float3 uDarkColor;
float3 uLightColor;

// 与火爪相同的四角插值噪声。每层沿着气流错开，全部在像素着色器生成。
float Noise(float2 p)
{
    float2 cell = floor(p), f = frac(p);
    f = f * f * (3.0 - 2.0 * f);
    float4 q = frac(dot(cell, float2(0.1031, 0.11369)) + float4(0, 0.1031, 0.11369, 0.21679));
    q *= q + 33.33;
    q = frac(q * (q + 3.17));
    float2 x = lerp(q.xz, q.yw, f.x);
    return 2.0 * lerp(x.x, x.y, f.y) - 1.0;
}

// 白热只留给焰芯，边缘保留本次释放锁定的灌注色。输出预乘 Alpha。
float4 Fire(float heat, float glow)
{
    float3 rim = uDarkColor * lerp(0.38, 1.29, smoothstep(0.0, 0.36, heat));
    float3 color = lerp(rim, uLightColor, smoothstep(0.27, 0.86, heat));
    color = lerp(color, 1.0, smoothstep(0.86, 1.0, heat));
    float alpha = saturate(heat * 2.65 + glow);
    return float4(color * alpha + uDarkColor * glow, alpha);
}

// 四边共享同一平面流场；用平滑的边距混合拐角，不在对角线上切换 UV。
float4 ScreenEdgePS(float2 uv : TEXCOORD0, float4 tint : COLOR0) : COLOR0
{
    float2 p = (uv - 0.5) * float2(uAspect, 1.0);
    float2 d = float2(uAspect, 1.0) * 0.5 - abs(p);
    float reach = 0.115 * uStrength;
    [branch] if (min(d.x, d.y) >= reach) return 0;
    float corner = saturate(1.0 - abs(d.x - d.y) / 0.067);
    float inset = min(d.x, d.y) - 0.01675 * corner * corner;
    float depth = inset / max(reach, 0.001);
    float2 flow = p * 21.0 + float2(uTime * 1.85, uTime * 3.8) + depth * float2(0.92, 0.62);
    float swell = Noise(flow);
    float curl = Noise(flow * 2.36 + float2(swell, depth - uTime * 2.5));
    float grit = Noise(flow * 5.3 + curl * 0.78);
    float n = 0.55 * swell + 0.31 * curl + 0.14 * grit;
    float edge = depth - 0.20 - n * 0.34;
    float charred = 1.0 - smoothstep(-0.11, 0.04, edge);
    float heat = (1.0 - smoothstep(0.012, 0.27 + swell * 0.12, abs(edge - 0.08)))
        * smoothstep(-0.55, 0.90, n + grit * 0.28) * 0.84;
    float4 fire = Fire(heat, 0.18 * (1.0 - smoothstep(0.0, 0.73, edge)));
    fire.a += (1.0 - fire.a) * charred * 0.93;
    return fire * (uStrength * 0.79 * (1.0 - smoothstep(0.71, 1.0, depth))) * tint;
}

// 爆发时向两侧展开弧形飞羽；后缘被气浪撕开，火环断续外扩。
float4 BurstPS(float2 uv : TEXCOORD0, float4 tint : COLOR0) : COLOR0
{
    float2 p = uv * 2.0 - 1.0;
    float t = saturate(uTime), push = t * (2.0 - t);
    float x = abs(p.x), r = length(p);
    float2 wind = float2(x * 5.0 - 6.0 * push, p.y * 8.0 + x * x * 5.4);
    float curl = Noise(wind + p.x * 0.87);
    float fray = Noise(wind * 2.7 + curl * 0.9);
    float grit = Noise(wind * 5.7 + fray);
    float n = curl * 0.53 + fray * 0.31 + grit * 0.16;
    float span = 0.12 + push * 0.91;
    float u = x / span;
    float plume = (p.y + x * (0.39 + 0.53 * u) + 0.14 * push + n * 0.093) / (0.12 + 0.54 * x);
    float feather = plume * 4.2 + 0.3 * curl;
    float barbs = abs(frac(feather + 0.5) - 0.5);
    float reach = u + plume * 0.27 - n * 0.12;
    float wing = smoothstep(-0.42, 0.08, plume) * (1.0 - smoothstep(0.93, 1.45, plume))
               * (1.0 - smoothstep(0.78, 1.10, reach + barbs * 0.42)) * smoothstep(0.0, 0.14, x);
    float jets = wing * (1.0 - smoothstep(0.02, 0.48, barbs)) * (0.94 + fray * 0.34);
    float dist = r - (0.11 + push * 0.77) + n * 0.068;
    float wave = (1.0 - smoothstep(0.0, 0.073, abs(dist))) * (0.73 + n * 0.65);
    float halo = 1.0 - smoothstep(0.0, 0.19, abs(dist));
    float fade = (1.0 - smoothstep(0.32, 1.0, t)) * (1.0 - smoothstep(0.87, 1.0, max(x, abs(p.y))));
    return Fire(max(jets + wing * 0.20, wave), 0.24 * (halo + wing)) * fade * tint;
}

technique ScreenEdge
{
    pass Pass0 { PixelShader = compile ps_3_0 ScreenEdgePS(); }
}
technique Burst
{
    pass Pass0 { PixelShader = compile ps_3_0 BurstPS(); }
}
