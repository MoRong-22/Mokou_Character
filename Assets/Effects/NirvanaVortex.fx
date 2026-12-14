// 主动与重生使用同一风柱投影，沿相同的螺旋上卷。
float uTime;
float uProgress;
float uSpin;
float uFormation;
float uExpansion = 1.0;
float uBurst;
float uLayer = 1.0;
float uShellRadius = 0.5;
float uShellIndex;
float4 uCanvas = float4(1.0, 1.0, 0.0, 0.0);
float3 uDarkColor = float3(0.65, 0.06, 0.01);
float3 uLightColor = float3(1.0, 0.72, 0.2);

static const float HalfHeight = 1.2;
static const float CameraDistance = 3.5;

// 与 NirvanaVortexShape.Center 一致，脚底固定，中心线仅轻微弯曲。
float Center(float h)
{
    h = saturate(h);
    return smoothstep(0.0, 0.16, h) * h *
        (sin(h * 6.0 - uSpin * 0.35) * 0.035 + sin(h * 10.0 + uSpin * 0.20) * 0.015);
}

// 求观察射线与腰形壳体的两个交点，不使用逐步光线步进。
float2 ShellHits(float3 ray, float radius)
{
    float b = radius * radius * 1.2 / (HalfHeight * HalfHeight);
    float a = dot(ray.xz, ray.xz) - b * ray.y * ray.y;
    float q = 2.0 * (CameraDistance * ray.z + b * HalfHeight * ray.y);
    float c = CameraDistance * CameraDistance - b * HalfHeight * HalfHeight - radius * radius;
    float discriminant = q * q - 4.0 * a * c;
    if (discriminant < 0.0 || abs(a) < 0.00001) return float2(-1.0, -1.0);
    float root = sqrt(discriminant);
    float t0 = (-q - root) / (2.0 * a);
    float t1 = (-q + root) / (2.0 * a);
    return float2(min(t0, t1), max(t0, t1));
}

float3 ShellPoint(float2 texCoord)
{
    float2 baseUV = texCoord * uCanvas.xy + uCanvas.zw;
    // 340×280 的基础范围映射到局部空间；Y=0 是脚底，前后表面都不会沉入地面。
    float2 screen = float2((baseUV.x - 0.5) * (340.0 / (280.0 / 2.4)), (1.0 - baseUV.y) * 2.4);
    screen.x -= Center(screen.y / 2.4);
    float3 ray = float3(screen, -CameraDistance);
    float radius = uShellRadius * uExpansion;
    float2 hits = ShellHits(ray, radius);
    float t = uLayer > 0.0 ? hits.x : hits.y;
    if (t <= 0.0) return 0;
    return float3(0.0, 0.0, CameraDistance) + ray * t;
}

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

// 不死鸟附体：三层螺旋沿风柱上卷。绕轴坐标直接旋转，前后半面在切线处连续。
float4 Vortex(float2 texCoord, float4 tint, bool rebirth)
{
    float3 p = ShellPoint(texCoord);
    float h = p.y / 2.4;
    [branch] if (h <= 0.0 || h >= 1.0) return 0;

    float layer = uShellIndex;
    // 每层沿原先的螺距绕轴，纹理随焰带一起运动，避免竖向噪声盖过旋转。
    float phase = uSpin * (0.90 + 0.12 * layer) - h * 7.06858347 + layer * 1.8;
    float rise = h - uTime * 0.16;
    float2 unit = normalize(p.xz);
    float2 rot = float2(cos(phase), sin(phase));
    float2 axis = float2(dot(unit, float2(rot.x, -rot.y)), dot(unit, rot.yx));
    float2 wind = axis * 2.5 + float2(h * 1.8, rise * 5.2);
    float billow = Noise(wind + layer * 7.3);
    float fray = Noise(wind * 2.8 + float2(billow, rise * 3.5));
    float ash = Noise(wind * 6.5 + fray * 0.64);
    float gust = billow * 0.58 + fray * 0.26 + ash * 0.16;
    // 一对明焰与偏细的分叉。先在风眼点燃，再向外补出整条带。
    float ridge = abs(axis.x + gust * 0.35);
    // 重生收尾时略微放宽上半段的火羽，不改变旋转方向。
    if (rebirth) ridge -= smoothstep(0.78, 0.98, uProgress) * h * 0.14;
    float crown = smoothstep(0.66, 0.99, h + gust * 0.15);
    float gather = saturate((uFormation - 0.14 * (2.0 - layer)) * 1.4);
    float tear = (1.0 - gather) * 0.53 + crown * 0.74 + uBurst * 1.38;
    float body = 0.51 + gust * 0.56 + layer * 0.048 - ridge - tear;
    float vein = 1.0 - smoothstep(0.015, 0.105, abs(ridge - 0.42 + fray * 0.09));
    float heat = smoothstep(-0.10, 0.76, body) * (0.94 + 0.18 * fray)
               + vein * smoothstep(-0.18, 0.23, body) * 0.36;
    float rim = smoothstep(-0.47, 0.40, body) * 0.26;
    float fade = smoothstep(0.0, 0.054, h) * (1.0 - smoothstep(0.87, 1.0, h));
    fade *= smoothstep(0.0, 0.32, gather) * (1.0 - smoothstep(0.43, 1.0, uBurst));
    float facing = uLayer > 0.0 ? lerp(0.43, 1.0, smoothstep(0.08, 0.31, h)) : 0.68;
    // 切线附近收细火舌，淡化前后壳相交的硬竖边。
    float radius = uShellRadius * uExpansion;
    float3 normal = float3(p.x, -radius * radius * (p.y - HalfHeight) / HalfHeight, p.z);
    float graze = abs(dot(normal, float3(0, 0, CameraDistance) - p)) / (radius * CameraDistance);
    fade *= smoothstep(0.025, 0.42, graze);
    // 散开时顶端留出缓冲，避免火尖碰到局部画布的上边。
    fade *= smoothstep(0.0, 0.07, texCoord.y);
    return Fire(heat, rim) * (fade * facing) * tint;
}

float4 NirvanaVortexPS(float2 uv : TEXCOORD0, float4 tint : COLOR0) : COLOR0
{
    return Vortex(uv, tint, true);
}

float4 PhoenixVortexPS(float2 uv : TEXCOORD0, float4 tint : COLOR0) : COLOR0
{
    return Vortex(uv, tint, false);
}

technique NirvanaVortex
{
    pass NirvanaVortexPass
    {
        PixelShader = compile ps_3_0 NirvanaVortexPS();
    }
}
technique PhoenixVortex
{
    pass PhoenixVortexPass
    {
        PixelShader = compile ps_3_0 PhoenixVortexPS();
    }
}
