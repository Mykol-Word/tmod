"""makes the menu's sounds: a minute of felt piano over quiet strings that loops, and soft taps for its buttons

usage: menu_sounds.py <project folder>   (needs numpy and ffmpeg)
"""

import json
import os
import subprocess
import sys
import tempfile
from pathlib import Path

import numpy as np

RATE = 44100
SECONDS = 60
BARS = 16
BEAT = SECONDS / BARS / 4
LENGTH = RATE * SECONDS
LOUDEST = 0.5

# notes are midi notes: how many bars a chord lasts, what the left hand breaks it into, and what the strings hold
CHORDS = [
	(2, (39, 46, 55, 62, 65), (51, 58, 62, 67)),
	(1, (43, 50, 58, 65), (50, 58, 62, 65)),
	(1, (36, 43, 51, 58, 62), (51, 55, 58, 62)),
	(2, (44, 51, 60, 67), (51, 55, 60, 67)),
	(1, (41, 48, 56, 63, 67), (51, 56, 60, 67)),
	(1, (46, 53, 56, 60, 63), (53, 56, 60, 63)),
	(2, (44, 51, 60, 62, 67), (51, 60, 62, 67)),
	(1, (43, 50, 58, 65), (50, 58, 62, 65)),
	(1, (36, 43, 53, 58, 52), (52, 55, 58, 61)),
	(1, (41, 48, 56, 63, 67), (51, 56, 60, 67)),
	(1, (44, 51, 59, 65), (51, 56, 59, 65)),
	(1, (46, 51, 55, 62), (51, 55, 58, 62)),
	(1, (46, 53, 56, 60, 63), (53, 56, 60, 63)),
]

# when the left hand plays, in beats, in the bars that take turns
FIGURES = [(0, 0.5, 1, 1.5, 2.5), (0, 1, 1.5, 3), (0, 0.5, 1.5, 2, 3.5), (0, 0.5, 1, 2)]

# the right hand, by bar: beat, note and how hard
TUNE = [
	[(1.5, 70, 0.5), (2, 74, 0.7), (3.5, 72, 0.45)],
	[(0.5, 67, 0.5), (3, 65, 0.35), (3.5, 67, 0.4)],
	[(0, 70, 0.6), (2.5, 74, 0.5)],
	[(0, 75, 0.7), (1.5, 74, 0.5), (2, 70, 0.45)],
	[(0.5, 72, 0.6), (0.5, 63, 0.35), (3, 70, 0.4)],
	[(0, 67, 0.5), (2.5, 63, 0.35), (3, 67, 0.4)],
	[(0, 68, 0.55), (1.5, 67, 0.4), (2, 72, 0.6)],
	[(0.5, 70, 0.5)],
	[(1, 75, 0.55), (1.5, 79, 0.75), (3, 77, 0.55)],
	[(0.5, 74, 0.6), (0.5, 67, 0.35), (2.5, 72, 0.45), (3, 70, 0.4)],
	[(0, 74, 0.6), (2.5, 70, 0.4)],
	[(0, 73, 0.6), (1, 72, 0.45), (2.5, 70, 0.4)],
	[(0.5, 68, 0.5), (2, 72, 0.5), (3, 75, 0.6)],
	[(0, 71, 0.6), (2, 68, 0.4)],
	[(0, 67, 0.5), (2.5, 65, 0.35)],
	[(1, 65, 0.35)],
]


# returns how many times a second a note swings
def find_hertz(pitch):
	return 440 * 2 ** ((pitch - 69) / 12)


# adds a sound to both sides, whose end comes back at the start so that the loop has no seam
def add(track, start, sound, side):
	at = (round(start * RATE) + np.arange(len(sound))) % LENGTH
	track[0, at] += sound * np.cos((side + 1) * np.pi / 4)
	track[1, at] += sound * np.sin((side + 1) * np.pi / 4)


# returns a piano's note played on felt: two strings a hair apart, duller the softer it is hit, let go after some seconds
def strike(pitch, force, seconds, random):
	time = np.arange(round((seconds + 0.6) * RATE)) / RATE
	base = find_hertz(pitch)
	sound = np.zeros(len(time))

	for overtone in range(1, 13):
		hertz = base * overtone * np.sqrt(1 + 0.0004 * overtone ** 2)

		if hertz > 5000:
			break

		share = np.sin(np.pi * overtone * 0.13) * np.exp(-overtone * (1.25 - 0.75 * force)) * random.uniform(0.85, 1.15)
		dying = (0.35 + base / 900) * (1 + 0.35 * (overtone - 1))
		fading = 0.65 * np.exp(-time * dying * 2.6) + 0.35 * np.exp(-time * dying * 0.6)

		for cents in (-0.7, 0.8):
			sound += share * fading * np.sin(2 * np.pi * hertz * 2 ** (cents / 1200) * time + random.uniform(-0.4, 0.4))

	knock = np.convolve(random.standard_normal(len(time)), np.hanning(160) / 80, "same") * np.exp(-time * 70)
	rise = np.minimum(time / (0.016 - 0.009 * force), 1)
	let_go = np.exp(-np.maximum(time - seconds, 0) * 9) * np.minimum((time[-1] - time) / 0.05, 1)
	return (sound + 0.05 * knock) * np.sin(rise * np.pi / 2) ** 2 * let_go * force ** 1.4


# returns a note held by a few players who are never quite together
def bow(pitch, seconds, random):
	time = np.arange(round((seconds + 3) * RATE)) / RATE
	sound = np.zeros(len(time))

	for _ in range(4):
		sway = 0.0009 * np.sin(2 * np.pi * random.uniform(3.8, 5) * time + random.uniform(0, 6.28)) * np.minimum(time / 3, 1)
		turn = 2 * np.pi * np.cumsum(find_hertz(pitch + random.uniform(-0.06, 0.06)) * (1 + sway)) / RATE

		for overtone in range(1, 8):
			sound += np.sin(turn * overtone + random.uniform(0, 6.28)) / overtone ** 1.7

	swell = np.sin(np.minimum(time / 2.4, 1) * np.pi / 2) ** 2 * np.cos(np.clip((time - seconds) / 3, 0, 1) * np.pi / 2) ** 2
	return sound * swell


# returns a track with each pitch as loud as a function of its frequency says
def shape(track, loudness):
	return np.fft.irfft(np.fft.rfft(track) * loudness(np.fft.rfftfreq(LENGTH, 1 / RATE)), LENGTH)


# returns the sound a track leaves in a wooden room, whose brighter part dies sooner
def echo(track, random):
	time = np.arange(LENGTH) / RATE
	sides = []

	for side in range(2):
		noise = random.standard_normal(LENGTH)
		low = shape(noise, lambda hertz: 1 / (1 + (hertz / 600) ** 2)) * np.exp(-time * 2.2)
		high = shape(noise, lambda hertz: (hertz / 600) ** 2 / (1 + (hertz / 600) ** 2) / (1 + (hertz / 2500) ** 2)) * np.exp(-time * 4.5)
		room = np.roll((low + 0.6 * high) * np.minimum(time / 0.03, 1), round(0.022 * RATE))
		room /= np.sqrt(np.sum(room ** 2))
		sides.append(np.fft.irfft(np.fft.rfft(0.75 * track[side] + 0.25 * track[1 - side]) * np.fft.rfft(room), LENGTH))

	return np.array(sides)


# returns when a beat of the piece is played, as a hand leans into a phrase and lingers at its end
def find_time(beat, random):
	lean = 0.07 * np.sin(2 * np.pi * beat / 16) + 0.025 * np.sin(2 * np.pi * beat / 8 + 1)
	return beat * BEAT + lean + random.normal(0, 0.009)


# returns a low tap, as of a finger on felt, that drops from one pitch to another
def tap(seconds, high, low, random):
	time = np.arange(round(seconds * RATE)) / RATE
	hertz = low + (high - low) * np.exp(-time * 60)
	body = np.sin(2 * np.pi * np.cumsum(hertz) / RATE)
	felt = np.convolve(random.standard_normal(len(time)), np.hanning(90) / 45, "same")
	fade = np.minimum(time / 0.004, 1) * np.exp(-time * 6 / seconds) * np.minimum((seconds - time) / 0.01, 1)
	return (body + 0.5 * felt * np.exp(-time * 90)) * fade


# writes a sound as an ogg, as loud at most as it says
def save(sound, loudest, target):
	target.parent.mkdir(parents=True, exist_ok=True)
	data = (sound * loudest / np.max(np.abs(sound))).astype("<f4").tobytes()
	made = Path(tempfile.gettempdir()) / target.name
	subprocess.run(["ffmpeg", "-y", "-loglevel", "error", "-f", "f32le", "-ar", str(RATE), "-ac", str(sound.ndim), "-i", "-", "-c:a", "libvorbis", "-q:a", "4", "-map_metadata", "-1", str(made)], input=data, check=True)
	target.write_bytes(made.read_bytes())
	os.remove(made)


# returns the music, both sides beside each other
def compose():
	random = np.random.default_rng(11)
	piano, strings = np.zeros((2, LENGTH)), np.zeros((2, LENGTH))
	bar = 0

	for bars, broken, held in CHORDS:
		end = (bar + bars) * 4

		for i, pitch in enumerate(held):
			add(strings, bar * 4 * BEAT - 0.9, bow(pitch, bars * 4 * BEAT, random), (-0.6, 0.35, -0.25, 0.6)[i])

		for played in range(bar, bar + bars):
			swell = 0.85 + 0.15 * np.sin(np.pi * (played % 8) / 7)

			for i, beat in enumerate(FIGURES[played % len(FIGURES)]):
				pitch = broken[min(i, len(broken) - 1)] if played == bar else broken[(i + 1) % len(broken)]
				force = (0.5 if i == 0 else 0.33) * swell * random.uniform(0.85, 1.12)
				start = played * 4 + beat
				add(piano, find_time(start, random), strike(pitch, force, (end - start) * BEAT + 0.15, random), (pitch - 62) / 45)

			for beat, pitch, force in TUNE[played]:
				start = played * 4 + beat
				ringing = min((end - start) * BEAT + 0.3, 5)
				add(piano, find_time(start, random) + 0.012, strike(pitch, force * swell * random.uniform(0.94, 1.06), max(ringing, 1.2), random), (pitch - 62) / 45)

		bar += bars

	strings = np.array([shape(side, lambda hertz: 1 / (1 + (hertz / 520) ** 2)) for side in strings])
	piano /= np.sqrt(np.mean(piano ** 2))
	strings /= np.sqrt(np.mean(strings ** 2))
	dry = piano + 0.3 * strings
	wet = echo(piano + 0.45 * strings, random)
	mixed = 0.8 * dry + 0.55 * np.array([shape(side, lambda hertz: (hertz / 180) ** 2 / (1 + (hertz / 180) ** 2)) for side in wet])

	# no rumble, less mud, and dull as through a wall
	mixed = np.array([shape(side, lambda hertz: (hertz / 55) ** 2 / (1 + (hertz / 55) ** 2) * (1 - 0.3 * np.exp(-((hertz - 260) / 120) ** 2)) / np.sqrt(1 + (hertz / 1500) ** 4)) for side in mixed])

	# the peaks lean in, and the pitch drifts as an old tape's does
	mixed = np.tanh(mixed / np.std(mixed) * 0.14)
	time = np.arange(LENGTH)
	drift = 9 * np.sin(2 * np.pi * 23 * time / LENGTH) + 2 * np.sin(2 * np.pi * 131 * time / LENGTH + 1)
	return np.stack([np.interp(time + drift, time, side, period=LENGTH) for side in mixed], axis=1)


def main():
	assets = Path(sys.argv[1]) / "Assets"
	random = np.random.default_rng(5)
	save(tap(0.07, 330, 230, random), LOUDEST, assets / "ui/sounds/soft_over.ogg")
	save(tap(0.14, 300, 150, random), LOUDEST, assets / "ui/sounds/soft_press.ogg")

	music = assets / "music/sleepy_loop.ogg"
	save(compose(), LOUDEST, music)
	about = music.with_suffix(".ogg.meta")

	if not about.exists():
		about.write_text(json.dumps({"loop": True, "start": 0, "end": 0}, indent=2))


if __name__ == "__main__":
	main()
