using Vector = System.Numerics.Vector3;

// the point of a map's miniature skybox room that lines up with the map's centre, and how much larger the room is drawn
public sealed record BspSky( Vector Origin, float Scale );
