# Member A · Chinese kitchen
Open Restaurant.unity and enter the Chinese restaurant. The plaza owns the XR player. Chinese.unity is loaded additively. Do not add a second active player.

## Demonstration
1. Pick up the egg and touch the yellow bowl. Bring the whisk to the bowl. Lift the rice and vegetables in turn.
2. Select Heat ON. Hold the oil bottle near the wok and tilt it. The second burner starts the scripted drill.
3. Move to the exit or select Safe exit. Select Warn / evacuate. Move beyond the doorway and select Simulate 999. This is an in-app simulation. The player relocates to the reset workstation.
4. Bring the egg bowl, rice and vegetables to the wok. Move the spatula left, right, left, right, left. Bring seasoning to the wok and switch off the heat.
5. Bring the empty plate to the wok and take the filled plate to the service counter. Read the result. Retry restarts the round. Next moves to the next entrance.
6. For the conditional checks, pause before adding egg after the drill, or pause during stirring. After the warning switch off the heat and wait four seconds before selecting Reset pan. A burnt batch restarts preparation. The staged alarm only plays once per round.

## Integration
FriedRiceRound exposes Step, Score, Complete and Feedback. The station uses KitchenLevel.Router for retry, next level and returning to the plaza. The portal retains the Chinese module inside a narrow outdoor corridor during the fire drill. No keyboard input is added by this module.

## Hardware acceptance record
Record headset model, build identifier and tester. Check both hands, ingredient reach, visibility, safe exit from both positions, telephone selection beyond the doorway, retry, re-entry and audio cleanup. Test dropping every tool. Record one correct run and one recovered error. Editor logic checks cannot establish tracking, locomotion comfort or controller bindings.
