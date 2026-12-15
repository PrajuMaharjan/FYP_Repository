# Controls

Works with the new Input System and the old Input Manager. Set **Your Player** on `MatchController` (1 to 6; 0 = AI-only demo).

## Keys

| Action | Key |
|---|---|
| Move towards the net | W or Up arrow |
| Move away from the net | S or Down arrow |
| Move left / right (as you see it) | A / D or Left / Right arrows |
| Jump | Space |
| Dive | Left Shift |
| Play the ball (pass, set, spike, serve, dive save) | Left mouse button or E |
| Aim | Move the mouse (the ball goes to the floor point under the cursor) |
| Debug text and event log | F1 |

"Up" always means towards the net, on either side of the court.

## Playing the ball

One button does everything. The game picks the action from where the ball is when you press.

| Situation | Result |
|---|---|
| Ball 0.4 to 1.6 m up, within about 0.6 m of you, first touch | Forearm pass (receive) |
| Ball about 1.5 to 2.3 m up, second touch | Set |
| You are in the air and the ball is near your hands | Spike |
| You are diving or sliding and the ball is low (0.1 to 0.7 m) within 1 m | Dive save |

Nothing happens if the ball is out of reach. There is no timing grade (pass quality stars are Sprint 3).

## Serving

1. Wait until it is your serve. A banner appears.
2. Aim with the mouse.
3. Click. Standing gives a float serve.
4. For a jump serve, press Space and click while your hands are high.
5. If you do not serve within about 8 seconds, the AI serves for you.

## Attacking

1. Stand near the net and let your setter set the ball.
2. Press Space to jump.
3. Click while you are in the air and the ball is in reach.
4. Aim deep on the opponent's court.

Take off in front of the 3 m line if you are front row. Back-row players must take off behind it.

## Defending

- **Block:** front row only. Jump at the net with Space as the attacker hits.
- **Dive:** Left Shift lunges in the direction you are moving (or the way you face if no key is held). You slide, then are down for about half a second.

## Rules that apply to you

- At most three touches per side. You may not touch twice in a row. Both are faults.
- Blocking a serve is a fault. A back-row block is a fault.
- A ball touching the line is in.
- Rotation, scoring and side changes are automatic.
- The overlap rule is not applied to you (set `HumanOverlapFaults` in `SimConfig` to turn it on).

## Aim and the landing marker

The mouse ray hits the floor, and that point is the target. Aim on your own court for passes and sets. An aim that is out stays out, and one that cannot clear the net becomes a net ball.

`LandingMarker` draws a ring where the ball will land: green = in, red = out.

## Camera

`PlayerFollowCamera` sits behind your player and looks at the net. Turn off `FreeFlyCamera`: it uses the same keys.