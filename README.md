<p align="center">
  <img src="images/logo-iade.png" alt="IADE - Faculdade de Design, Tecnologia e Comunicação | Universidade Europeia" width="450">
</p>

<h1 align="center">B.O.L.T.</h1>
<h3 align="center">Feel VR with your own body</h3>

B.O.L.T. is a controller-free VR experience for Meta Quest. After a work accident, the player gets a mechanical arm with four tools. The tool buttons sit on the player's own forearm (self-haptics): touch a button with the left index finger to pick a tool, then make the matching hand gesture to use it. A sarcastic robot guide, B.O.L.T., teaches the tools in the Rehabilitation Annex, then the player goes back to the factory floor and finally fights B.O.L.T.

## Team

| Name | Student No. | Role |
|---|---|---|
| Miroslava Mikhaylova | 20240139 | VR Developer, Level Designer |
| Francisco Vilhena | 20250431 | 3D Model Designer |
| Mark Sutormin | 20250087 | Game Designer, Sound Designer |
| Dennis Hanstein | 20262028 | VR Developer, Interaction Developer |

## Requirements

- Meta Quest 3 (Quest 2 also works)
- Hand tracking ON: Settings > Movement tracking > Hand and body tracking
- Developer Mode ON: Meta Horizon phone app > Devices > Headset Settings > Developer Mode
- Windows 10/11 PC and a USB-C cable (or AirLink)

## Install and launch

Download `B.O.L.T.Both.builds.zip` from the [v2.0 release](https://github.com/franciscoxvilhena/VR_Project_BOLT/releases/tag/v2.0). It contains two builds.

### Option A: Meta build (runs on the headset)

1. Install Meta Quest Developer Hub (or SideQuest) on the PC.
2. Connect the headset with USB-C and accept "Allow USB debugging" inside the headset.
3. Open the folder `B.O.L.T. - Meta build` and drag `VRBuild.apk` into Developer Hub (or SideQuest).
4. In the headset, open Library > Unknown Sources and select B.O.L.T.

### Option B: Windows build (PC VR through Quest Link)

1. Install the Meta Quest Link app on the PC.
2. Connect the headset with USB-C (or AirLink), then select Quest Link in the headset and choose your PC.
3. Open the folder `B.O.L.T. - windows build` and double-click `B.O.L.T.exe`.

### Option C: Open the Unity project

1. Clone the repository (Git LFS is required for models, textures and sounds):
   ```bash
   git lfs install
   git clone https://github.com/franciscoxvilhena/VR_Project_BOLT.git
   ```
2. Open it in Unity Hub with Unity 6000.3.23 (Android Build Support for Quest builds). Packages: XR Hands, XR Interaction Toolkit and OpenXR.
3. Open `Assets/Scenes/OpeningScene` and press Play with the headset connected through Quest Link.

## Controls

Put the controllers down: your hands appear as virtual hands. Keep them in view of the headset and in good light.

- **Grab (beginning):** close your hand into a fist on the object.
- **Pick a tool:** touch a button on your right forearm with your left index finger.
- **Use a tool:** hold its gesture with the right hand.

| Tool | Gesture | |
|---|---|---|
| **Hammer** | Fist | <img src="images/fig01-fist.png" alt="Fist" width="200"> |
| **Knife** | Whole flat hand | <img src="images/fig02-palm.png" alt="Flat hand" width="200"> |
| **Scissors** | Peace sign, open and close index and middle fingers | <img src="images/fig03-peace-sign.png" alt="Peace sign" width="200"> |
| **Blow torch** | L-shaped (pistol) gesture | <img src="images/fig04-l-shaped-gesture.png" alt="L-shaped gesture" width="150"> |

An action only works if the right tool is selected and the right gesture is held. To change tool, touch another button.

## Gameplay

1. **Beginning (factory):** follow the instructions and put the cubes into the container. The accident happens.
2. **Tutorial (Rehabilitation Annex):** B.O.L.T. teaches the four tools one by one. Highlighted objects show where to use each tool.
3. **Factory:** use the tools on the factory tasks. Coloured cues show which tool each object needs.
4. **Boss fight:** select and use the tools quickly to fight B.O.L.T.

To quit, open the Meta menu (raise your palm and pinch index and thumb) and choose Quit.

## Project structure

- `Assets/Scenes`: OpeningScene (build scene)
- `Assets/BOLT`: B.O.L.T. robot, environments, boss fight and tutorial scenes
- `Assets/Francisco`: arms (TrackedArms), pipes, cauldron, platform ride
- `Assets/Mira`: tools, interactables, gesture holograms, interactions
- `Assets/VRPrototype`: hand tracking and gesture recognition
- `Assets/HammerInteraction`: hammer and nail interaction
