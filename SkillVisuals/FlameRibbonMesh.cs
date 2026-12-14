using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Mokou_Character.SkillVisuals;

/// <summary>把按时间记录的世界路径转换成连续火焰带；复用顶点数组，不持有 GPU 资源。</summary>
internal sealed class FlameRibbonMesh
{
    internal VertexPositionColorTexture[] Vertices { get; }
    internal FlameRibbonMesh(int capacity) => Vertices = new VertexPositionColorTexture[capacity * 2];

    /// <summary>normals 始终指向轨迹外侧；distance 使用累计路程，淘汰旧点不会重置纹理。</summary>
    internal int Build(Vector2[] positions, Vector2[] normals, float[] times, float[] distance,
        int start, int count, float now, float lifetime, float halfWidth, Vector2 screenPosition)
    {
        if (count < 2 || lifetime <= 0f || halfWidth <= 0f) return 0;
        int capacity = positions.Length;
        int first = 0;
        while (first < count && now - times[(start + first) % capacity] >= lifetime) first++;
        if (count - first < 2) return 0;
        float oldest = distance[(start + first) % capacity];
        float newest = distance[(start + count - 1) % capacity];
        float length = newest - oldest;
        if (length < 0.1f) return 0;
        int vertexCount = 0;
        for (int i = first; i < count; i++)
        {
            int index = (start + i) % capacity;
            float life = Math.Clamp(1f - (now - times[index]) / lifetime, 0f, 1f);
            // 高速时相邻点相距三十多像素。保留等宽画布，把两端收尖交给像素着色器，
            // 避免短轨迹退化成零面积或在最后一段扭曲。只扩展碎焰的绘制空间。
            float width = halfWidth * 2f;
            Vector2 normal = normals[index];
            float normalLength = normal.LengthSquared();
            normal = normalLength > 0.0001f ? normal / MathF.Sqrt(normalLength) : Vector2.UnitY;
            Vector2 point = positions[index] - screenPosition;
            // R/G: 到头尾的距离（像素，超过 255 截断）；A: 该点剩余寿命。
            Color color = new(Math.Min(1f, (newest - distance[index]) / 255f),
                Math.Min(1f, (distance[index] - oldest) / 255f), 1f, life);
            float u = distance[index] / 96f;
            Vertices[vertexCount++] = new VertexPositionColorTexture(new Vector3(point - normal * width, 0f), color, new Vector2(u, 0f));
            Vertices[vertexCount++] = new VertexPositionColorTexture(new Vector3(point + normal * width, 0f), color, new Vector2(u, 1f));
        }
        return vertexCount;
    }

}
