using System.Numerics;

// ReSharper disable once CheckNamespace
namespace Content.Server.NPC.Pathfinding;

public sealed partial class PathfindingSystem
{
    private static void AddChunkForPoint(HashSet<Vector2i> chunks, Vector2 corner)
    {
        chunks.Add(new Vector2i(
            (int) Math.Floor(corner.X / ChunkSize),
            (int) Math.Floor(corner.Y / ChunkSize)));
    }
}
