// The same world-space footprint lights both the painted surface and moving sprites.
float RoomSpillWeight(float2 surfacePos, float2 source, float4 footprint, float4 occlusion)
{
    float t = (source.y - surfacePos.y) / max(source.y - footprint.y, 0.01);
    float width = lerp(footprint.z, footprint.w, saturate(t));
    float across = abs(surfacePos.x - lerp(source.x, footprint.x, t)) / max(width, 0.01);
    float weight = smoothstep(0, 0.22, t) * (1 - smoothstep(0.22, 1, t)) * (1 - smoothstep(0.12, 1, across));
    if (occlusion.y > occlusion.x && surfacePos.y < occlusion.z)
    {
        float atEdge = lerp(source.x, surfacePos.x, (source.y - occlusion.z) / max(source.y - surfacePos.y, 0.01));
        float blocked = smoothstep(occlusion.x - 0.12, occlusion.x, atEdge) * (1 - smoothstep(occlusion.y, occlusion.y + 0.12, atEdge));
        weight *= 1 - blocked;
    }
    return weight * occlusion.w;
}
