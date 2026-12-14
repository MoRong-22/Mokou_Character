// Resurrection 专用局部焚身与重现。输出预乘透明，无贴图、无屏幕滤镜。
float uTime;
float uProgress;
float uArriving;
float3 uDarkColor = float3(0.65, 0.06, 0.01);
float3 uLightColor = float3(1.0, 0.72, 0.20);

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

float4 BurnPS(float4 tint : COLOR0, float2 uv : TEXCOORD0) : COLOR0
{
    float t = saturate(uProgress), h = 1.0 - uv.y, x = uv.x * 2.0 - 1.0;
    float release = smoothstep(0.47, 0.98, t);
    float open = smoothstep(0.0, 0.72, t) * uArriving;
    float2 p = float2(x * 4.7 + sin(h * 8.0 - uTime * 6.0) * 0.64, h * 5.6 - uTime * 7.3);
    float curl = Noise(p), fray = Noise(p * 2.7 + curl * 0.9);
    float ash = Noise(p * 5.35 + fray * 0.76);
    float n = 0.55 * curl + 0.31 * fray + 0.14 * ash;
    float d = abs(x + n * (0.16 + 0.42 * h));
    float rise = lerp(smoothstep(h - 0.16, h + 0.13, t * 2.85), 1.0, uArriving);
    float edge = d - (0.59 - 0.42 * h + n * 0.31);
    float split = smoothstep(open * 0.82 - 0.18, open * 0.82 + 0.10, d + n * 0.24 - h * 0.28);
    float body = smoothstep(-0.16, 0.46, -edge + 0.33 * n - 0.18 * h);
    float vein = 1.0 - smoothstep(0.01, 0.11, abs(edge + 0.04 - fray * 0.1));
    float crown = 1.0 - smoothstep(0.54, 0.96, h + 0.14 * d - n * 0.26);
    float burn = max(body * (1.1 + n * 0.3), vein * (0.59 + fray * 0.39));
    float sweep = d - (0.19 + h * 0.55 + open * 0.28);
    float sparks = (1.0 - smoothstep(0.01, 0.12, abs(sweep))) * smoothstep(-0.06, 0.62, n + 0.11);
    float heat = max(burn * lerp(1.0, split, uArriving), sparks * 0.95) * crown;
    float fade = rise * smoothstep(0.0, 0.11, t) * smoothstep(0.02, 0.115, h);
    fade *= smoothstep(release - 0.15, release + 0.17, 0.42 + h * 0.37 + n * 0.46);
    fade *= 1.0 - smoothstep(0.82, 1.0, max(max(h,abs(x)),t));
    return Fire(heat, 0.29 * heat) * fade * tint;
}
technique Resurrection { pass Fire { PixelShader = compile ps_3_0 BurnPS(); } }
