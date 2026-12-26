# Member A · Chinese kitchen
Open Restaurant.unity and enter the Chinese restaurant. The plaza owns the XR player. Chinese.unity is loaded additively. Do not add a second active player.

## Interior and props
The room is one prefab: `Assets/_Kitchen/Training/Resources/ChineseKit/Chinese Kitchen Interior.prefab`. Restaurant.unity holds an instance of it under `Chinese Kitchen Training`. Move or edit objects in the prefab. ChineseStation spawns the tools, ingredients, buttons and flames from the other prefabs in the same folder.
- Left counter: egg, whisk, bowl, rice, vegetables. Back: range, with oil and salt on the right. Right counter: plate and service tray.
- Gas controls stand to the right of the range. The pan-fire board next to them appears only during the drill. The drill fire is on the left pan.
- Every material uses URP Lit or Unlit. Do not call GameObject.CreatePrimitive for visible objects: its default material can turn pink in a player build.
- Keep the counter positions in ChineseStation and in the prefab in step if either moves.

## Demonstration
1. Pick up the egg and hold it over the blue-and-white bowl. Bring the whisk to the bowl. Lift the rice and vegetables in turn.
2. Select Heat ON. Hold the oil bottle near the wok and tilt it. The left pan then catches fire and starts the scripted drill.
3. Select Warn others. Walk to the front door. The player moves to the red phone stand outside. Select Simulate 999 there. This is an in-app simulation. The player then returns to the range with the fire out. Continue from step 4.
   Extinguisher route: pick up the fire extinguisher at the end of the service counter instead. It sprays by itself while held. Point the hand ray (or the mouse) at the flames for three seconds. The fire goes out and the recipe continues at the egg, with no need to go outside.
4. Bring the egg bowl, rice and vegetables to the wok. Move the spatula left, right, left, right, left. Bring seasoning to the wok and switch off the heat.
5. Bring the empty plate to the wok and take the filled plate to the service counter. Read the result. Retry restarts the round. Next moves to the next entrance.
6. For the conditional checks, pause before adding egg after the drill, or pause during stirring. After the warning switch off the heat and wait four seconds before selecting Reset pan. A burnt batch restarts preparation. The staged alarm only plays once per round.

## Integration
FriedRiceRound exposes Step, Score, Complete and Feedback. The station uses KitchenLevel.Router for retry, next level and returning to the plaza. The portal retains the Chinese module inside a narrow outdoor corridor during the fire drill. No keyboard input is added by this module.

## Hardware acceptance record
Record headset model, build identifier and tester. Check both hands, ingredient reach, visibility, safe exit from both positions, telephone selection beyond the doorway, retry, re-entry and audio cleanup. Test dropping every tool. Record one correct run and one recovered error. Editor logic checks cannot establish tracking, locomotion comfort or controller bindings.

## 95-second group-video segment (record on the headset)
0–12 s: Enter Chinese Kitchen from the plaza. Show the ingredient bench, wok and exit. Demonstrate the grip with the bowl.
12–32 s: Crack and beat the egg, stage rice and vegetables, switch on the hob and tilt the oil bottle over the wok.
32–55 s: Show the alarm on the second burner. Warn others at the exit, leave the doorway and select the outdoor simulated phone. Show the return to the safe workstation.
55–77 s: Add the ingredients, perform the two return strokes, season and turn off the heat. Show the plate moving from the wok to the service counter.
77–95 s: Show the score, retry and explain one recovery. For an error-recovery insert, record a separate run and label the cut. Keep the group narration and the physical controller footage aligned.
