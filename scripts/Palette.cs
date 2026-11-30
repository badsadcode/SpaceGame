using Godot;

namespace SpaceGame;

/// <summary>
/// The game's complete chromatic vocabulary (see the design document, "Restricted palette").
/// Mirrors shaders/palette.gdshaderinc - change both together.
/// </summary>
public static class Palette
{
	public static readonly Color Charcoal = new("141B21");  // deepest shadow
	public static readonly Color Petrol = new("26363D");    // dark materials / foreground
	public static readonly Color Slate = new("52666D");     // mid-distance terrain / fog
	public static readonly Color Faded = new("899492");     // pale stone / distant haze
	public static readonly Color Parchment = new("E9CCA0"); // sky highlights / light / text
	public static readonly Color Burnt = new("B94D20");     // architecture / weathering
	public static readonly Color Vivid = new("F47732");     // equipment / navigation accents

	/// Fully rough, non-specular surface in a palette colour: the default for everything in this world.
	public static StandardMaterial3D Matte(Color c) => new() { AlbedoColor = c, Roughness = 1f, MetallicSpecular = 0f };
}
