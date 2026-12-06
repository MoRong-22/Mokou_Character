// 三层伪 3D 火焰，共用一个像素着色器；每层的前后表面分别绘制。
// C# 提供阶段参数，噪声贴图只加载一次。XNB 使用 NO_PRESHADER (256) 编译。
texture uNoiseTexture;
sampler NoiseSampler : register(s1) = sampler_state
{
    Texture = <uNoiseTexture>;
    MinFilter = Linear; MagFilter = Linear; MipFilter = None;
    AddressU = Wrap; AddressV = Wrap;
};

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

float4 NirvanaVortexPS(float2 texCoord : TEXCOORD0, float4 vertexColor : COLOR0) : COLOR0
{
    if (uProgress <= 0.0 || uProgress >= 1.0 || uFormation <= 0.0)
        return float4(0.0, 0.0, 0.0, 0.0);
    float2 baseUV = texCoord * uCanvas.xy + uCanvas.zw;
    // 340×280 的基础范围映射到局部空间；Y=0 是脚底，前后表面都不会沉入地面。
    float2 screen = float2((baseUV.x - 0.5) * (340.0 / (280.0 / 2.4)), (1.0 - baseUV.y) * 2.4);
    screen.x -= Center(screen.y / 2.4);
    float3 ray = float3(screen, -CameraDistance);
    float radius = uShellRadius * uExpansion;
    float2 hits = ShellHits(ray, radius);
    float t = uLayer > 0.0 ? hits.x : hits.y;
    if (t <= 0.0) return float4(0.0, 0.0, 0.0, 0.0);
    float3 p = float3(0.0, 0.0, CameraDistance) + ray * t;
    float h = p.y / 2.4;
    if (h <= 0.0 || h >= 1.0) return float4(0.0, 0.0, 0.0, 0.0);

    float angle = atan2(p.z, p.x);
    float phase = angle - h * 7.06858347 + uSpin * (0.90 + uShellIndex * 0.12) + uShellIndex * 1.8;
    // 圆周坐标连续，atan2 的正负 PI 接缝不会撕开纹理。
    float2 flow = float2(cos(phase) * 0.44 + h * 0.30,
                        sin(phase) * 0.44 + h * 1.20 - uTime * 0.16);
    float broad = tex2D(NoiseSampler, flow).r;
    float detail = tex2D(NoiseSampler, flow * 3.8 + float2(uShellIndex * 0.17, -uTime * 0.08)).r;
    float n = broad * 0.72 + detail * 0.28;
    float band = 0.5 + 0.5 * sin(phase * 2.0 + (broad - 0.5) * 4.4);
    float density = band * 0.48 + n * 0.72;
    // 先形成内焰，再让中、外层从细火丝补齐；不把小龙卷整体放大。
    float reveal = density - (1.0 - uFormation) * (0.80 - uShellIndex * 0.10);
    float threshold = lerp(0.52, 0.34, uShellIndex * 0.5);
    float body = smoothstep(threshold, threshold + 0.13, reveal);
    float breakup = smoothstep(0.24, 0.54, detail + band * 0.18);
    float lower = smoothstep(0.0, 0.045, h);
    float upper = 1.0 - smoothstep(0.77 + n * 0.10, 0.95 + n * 0.05, h);
    float fragments = 1.0 - smoothstep(detail - 0.10, detail + 0.20, uBurst * 1.25);
    float alpha = body * breakup * lower * upper * 0.92
        * fragments * (1.0 - smoothstep(0.30, 1.0, uBurst));

    float heat = smoothstep(0.43, 0.86, density);
    float core = smoothstep(0.79, 0.98, density) * smoothstep(0.36, 0.62, detail);
    // 沿用角色当前的暗焰/亮焰色，强化、咒火、暗影焰也使用同一组参数。
    float3 dark = saturate(uDarkColor);
    float3 light = saturate(uLightColor);
    float3 orange = lerp(dark, light, 0.45);
    float3 hot = lerp(light, float3(1.0, 0.96, 0.82), 0.22);
    float3 color = lerp(dark * 0.38, orange, heat);
    color = lerp(color, hot, core);

    float b = radius * radius * 1.2 / (HalfHeight * HalfHeight);
    float3 normal = normalize(float3(p.x, -b * (p.y - HalfHeight), p.z));
    color *= 0.64 + 0.36 * saturate(dot(normal, float3(-0.35777, 0.26833, 0.89443)));
    float4 result = float4(color * alpha, alpha);
    return float4(result.rgb * vertexColor.rgb * vertexColor.a, result.a * vertexColor.a);
}

technique NirvanaVortex
{
    pass NirvanaVortexPass
    {
        PixelShader = compile ps_3_0 NirvanaVortexPS();
    }
}
