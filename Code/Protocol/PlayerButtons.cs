using System;

// buttons a player can hold, numbered as gmod's IN_ enums
[Flags]
public enum PlayerButtons
{
	Attack = 1 << 0,
	Jump = 1 << 1,
	Duck = 1 << 2,
	Forward = 1 << 3,
	Back = 1 << 4,
	Use = 1 << 5,
	MoveLeft = 1 << 9,
	MoveRight = 1 << 10,
	Attack2 = 1 << 11,
	Reload = 1 << 13,
	Speed = 1 << 17,
	Walk = 1 << 18,
	Zoom = 1 << 19,
	Weapon1 = 1 << 20,
	Weapon2 = 1 << 21
}
