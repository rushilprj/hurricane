# Hurricane — 3D Mobile Action (Unity 6)

Built by **rushil_prj** — Rushil Prajapati.

> **Status:** In Development · Coming Soon

Hurricane is a Unity 6 (`6000.5.4f1`) 3D mobile action project powered by Universal Render Pipeline (`URP 17.5.0`), the New Input System (`1.19.0`), TextMeshPro, and video-driven UI flows.

---

## Tech Stack & Packages

- **Engine:** Unity `6000.5.4f1`
- **Rendering:** Universal Render Pipeline (`com.unity.render-pipelines.universal` `17.5.0`) with dedicated Mobile & PC renderer assets (`Assets/Settings/`)
- **Input:** Unity Input System (`com.unity.inputsystem` `1.19.0`) + `InputSystem_Actions.inputactions`
- **UI & Typography:** Unity UGUI (`2.5.0`), TextMeshPro, RenderTexture video backdrops (`SplashTexture.renderTexture`, `LoginTexture.renderTexture`)
- **Character Rig & Animation:** Mixamo humanoid (`Assets/AdamPlayer/Ch08_nonPBR.fbx`) with `PlayerAnimator.controller` (`Breathing Idle`, `Walking`, `Running`)

---

## C# Architecture (`Assets/Scripts/`)

| Script | Responsibility |
| --- | --- |
| `SplashController.cs` | Listens to `VideoPlayer.loopPointReached` on the splash video and transitions from `SplashPanel` to `LoginPanel`. |
| `LoginManager.cs` | Coordinates the full menu state machine (`SplashPanel` → `LoginPanel` → `GoogleNameInputPanel` → `LobbyPanel` → `MainGamePanel`), enforces a 10-character player name limit, detects tap-anywhere-to-play via `Pointer.current.press.wasPressedThisFrame` (filtering UI hits with `EventSystem.current.IsPointerOverGameObject()`), handles logout, and persists `PlayerName` in `PlayerPrefs`. |
| `PlayerController.cs` | Controls the 3D humanoid via `CharacterController` + `Animator`, reading horizontal/vertical axes, smooth `Quaternion.Slerp` character rotation, walk/run speed toggling (`LeftShift`), gravity, and `Speed` animator blending. |
| `UserProfileController.cs` | Manages player identity and soft currency (`PlayerPrefs` `PlayerName` & `PlayerCash`, defaulting to `GUEST_4836` and `$2,000`), HUD top-bar sync, and a `$500` paid rename flow. |
| `Button3DEffect.cs` | Implements `IPointerEnterHandler` / `Exit` / `Down` / `Up` for smooth `Vector3.Lerp` tactile hover (`1.05x`) and press (`0.95x`) scaling. |
| `ButtonColorEffect.cs` | Smooth `Color.Lerp` glass-to-neon-cyan button state transitions on pointer hover/press. |
| `LinkOpener.cs` | Opens the privacy policy URL via `Application.OpenURL`. |
| `ProfileManager.cs`, `SettingsController.cs`, `ShopController.cs` | Scaffolded controllers for upcoming profile, settings, and in-game shop modules. |

---

## Media & Video Flows (`Assets/Videos/`)

- `splash.mp4` — Animated fiery Hurricane title intro (`1280×720`)
- `login.mp4` — Atmospheric gothic cityscape login backdrop (`734×414`)
- `lobby.mp4` — Character lobby backdrop (`736×414`)
- `demo.mp4` — In-development showcase sequence (`736×414`)

---

## Getting Started

1. Clone this repository.
2. Open the project folder in **Unity Hub** using **Unity `6000.5.4f1`**.
3. Open `Assets/Scenes/SampleScene.unity` and press **Play**.
