# Controls

Works with the new Input System and the old Input Manager. Set **Your Player** on `MatchController` (1 to 6; 0 = AI-only demo).

**WASD moves. Arrow keys aim. Space is the action button.** The mouse is not needed (tick **Aim With Mouse** on `MatchController` for the old mouse-aim scheme).

## Keys

| Action | Input |
|---|---|
| Move towards / away from the net | W / S |
| Move left / right (as you see it) | A / D |
| Aim | Arrow keys (see Aiming) |
| Action: play the ball, jump, attack, sky ball, jump serve | Space (see below) |
| Float serve | Enter (or left mouse click) |
| Dive | Left Shift |
| Debug text and event log | F1 |

"Up" (W) always means towards the net, on either side of the court.

## Aiming (arrow keys)

Hold the direction when you press Space (or serve). Seen from behind your player:

| | left | middle | right |
|---|---|---|---|
| **back (deep)** | Up + Left | Up | Up + Right |
| **middle** | Left | no key | Right |
| **front (short)** | Down + Left | Down | Down + Right |

No key = the middle of the court. Left and right are as you see them, on both sides.

What the zone means depends on the contact:

| Contact | The held direction |
|---|---|
| Serve, spike, or your 3rd touch | The zone on the other court |
| Your 1st touch | Ignored: the ball goes to the setter |
| Your 2nd touch (a set) | Left / middle / right front-row hitter (Up or Down alone = the middle hitter). No key: the AI picks the hitter |

A yellow ring (`AimMarker`) on the floor shows where your next contact will go.

## What Space does

| Situation | Space does |
|---|---|
| Your serve | See Serving below |
| Ball on your side, your 1st or 2nd touch | Plays the ball: forearm pass, set, or a dive save if you are diving |
| Ball on your side, your 3rd touch, ball high (1.8 m or more) | First press: jump. Second press in the air: attack (spike) |
| Ball on your side, your 3rd touch, ball low | Plays it (a pass over the net) |
| Ball on the other side | Jump (to block, or to start an approach) |
| Between rallies, not serving | Jump |

Nothing happens if the ball is out of reach. There is no timing grade (pass quality stars are Sprint 3).

## Serving

| Serve | How |
|---|---|
| Float | Hold an aim direction, then press Enter (or click) |
| Sky ball (underhand, very high) | Hold Space for a quarter second or more, then let go |
| Jump serve | Tap Space to jump, then press Enter (or click) while you are in the air and your hands are high |

Keep the arrow held while you serve. If you do not serve within about 8 seconds, the AI serves for you. Serve from behind the end line.

## Attacking

1. Stay near the net and let your setter set the ball.
2. Press Space to jump (third touch, ball high).
3. Hold an aim direction and press Space again in the air when the ball is in reach.

Take off in front of the 3 m line if you are front row. Back-row players must take off behind it.

## Defending

- **Block:** front row only. With the ball on the other side, press Space to jump at the net as the attacker hits.
- **Dive:** Left Shift lunges in the direction you are moving (or the way you face if no key is held). While you are sliding, press Space for the save on a low ball within about 1 m. After the slide you are down for about half a second.

## Rules that apply to you

- At most three touches per side. You may not touch twice in a row. Both are faults.
- Blocking a serve is a fault. A back-row block is a fault.
- A ball touching the line is in.
- Rotation, scoring and side changes are automatic.
- The overlap rule is not applied to you (set `HumanOverlapFaults` in `SimConfig` to turn it on).

## Landing marker and camera

`LandingMarker` draws a ring where the ball will land: green = in, red = out. `PlayerFollowCamera` sits behind your player and looks at the net. Turn off `FreeFlyCamera`: it uses the same keys.

## Gamepad (planned, not built)

Left stick moves, right stick aims with the same nine zones (the stick direction is the arrow direction), South button = Space, West button = Enter (float serve), East button = dive.