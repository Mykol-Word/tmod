// messages the server's game code sends, numbered in the order gmod registers them
public enum UserMessage
{
	SayText = 3,
	TextMsg = 4,
	HudMsg = 5,
	ItemPickup = 8,
	Shake = 9,
	Fade = 10,
	Damage = 14,
	Lua = 23,
	AmmoPickup = 25,
	WeaponPickup = 26,
	NetworkVar = 27
}
