// something the player picked up, named by its class or ammo type
public sealed record Pickup( PickupKind Kind, string Name, int Amount = 0 );

public enum PickupKind
{
	Item,
	Ammo,
	Weapon
}
