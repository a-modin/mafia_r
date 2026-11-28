# Driving Prototype Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans for inline execution, or superpowers:subagent-driven-development if the user selects delegation. Track completion with the checkboxes below.

**Goal:** Собрать запускаемый 3D-прототип езды с камерой сверху и настраиваемым поведением машины.

**Architecture:** Один Rigidbody кузова и четыре WheelCollider; отдельные компоненты ввода, управления, визуализации, камеры и HUD. Инструмент редактора создаёт сцену и назначает ссылки; сохранённая сцена поставляется вместе с проектом.

**Tech Stack:** Unity 6000.3.5f1, C#, встроенная 3D-физика, Built-in Render Pipeline, клавиатурный ввод, Unity Test Framework.

**Spec:** `docs/superpowers/specs/2026-10-10-driving-prototype-design.md`

## Global Constraints

- Unity 6000.3.5f1; без платных пакетов и внешних моделей.
- Полигон примерно 160 × 160 метров, полностью трёхмерный автомобиль.
- Дорожный заднеприводный седан массой около 1400 кг; скорость ограничена примерно 120 км/ч.
- W/S — газ и тормоз с задним ходом после остановки; A/D — руль; Space — ручник; R — восстановление.
- Камера смотрит сверху под наклоном около 60 градусов, направление фиксировано относительно мира.
- Герой, посадка, здания, трафик и миссии вне первого этапа.
- Физика применяется с фиксированным шагом; ощущение езды оценивает пользователь.
- Репозитория Git пока нет: не требовать коммитов как условия выполнения. Все результаты сохранять в текущей папке проекта.

## Review Focus

- Обратный ввод на ходу: S сначала тормозит, задняя тяга появляется только около остановки; W аналогично при движении назад.
- Восстановление перевёрнутой машины: позиция, вращение, скорости и сглаженный ввод сброшены.
- Потеря контакта колёс: отсутствие искусственного приклеивания к земле и неограниченного стабилизирующего момента.
- Разная частота кадров: отсутствие существенных изменений разгона и рывков камеры.
- Повторное создание сцены: отсутствие дубликатов объектов и потерянных ссылок.

## Task 1: Project and vehicle control

**Files:** Create `Packages/manifest.json`, `ProjectSettings/ProjectVersion.txt`, `.gitignore`, `Assets/Driving/Scripts/VehicleInput.cs`, `Assets/Driving/Scripts/VehicleController.cs`, `Assets/Driving/Tests/Editor/VehicleControlTests.cs`, and runtime/editor test assembly definitions.

**Interfaces:**
- `VehicleInput`: properties `float Throttle`, `float Steering`, `bool Handbrake`; keyboard sampling in Update; reset request calls `VehicleController.ResetVehicle()`.
- `VehicleController`: `void SetInput(float throttle, float steering, bool handbrake)`, `void ResetVehicle()`, `float SpeedKph`, `void CaptureSpawnPose()`; serialized Rigidbody, WheelCollider references and tuning fields.
- Input processing helper: `static void ResolvePedals(float demand, float forwardSpeed, out float drive, out float brake)`; demand in [-1,1], forwardSpeed in m/s, stopping threshold 0.5 m/s.

- [x] Create minimum Unity project settings, assembly definitions and test framework dependency compatible with installed editor; confirm imports in batch mode.
- [x] Add tests: S at +10 m/s produces brake=1 and drive=0; S at 0 produces drive=-1 and brake=0; W at -10 produces brake=1 and drive=0; zero demand yields zero pedals. Run tests and capture missing implementation failure.
- [x] Implement input and controller with fixed-step torque, speed-dependent steering, suspension, tire friction, limited stabilisation and configurable tuning. Reverse speed capped independently at 25 km/h; forward cap about 120 km/h. Use Rigidbody interpolation.
- [x] Add reset test with nonzero velocity and angular velocity and displaced/rotated body; assert captured pose restored, velocities zero and pending drive input cleared.
- [x] Run Editor tests through Unity `-batchmode -runTests -testPlatform EditMode -testResults /tmp/unity-driving-editmode.xml -logFile /tmp/unity-driving-editmode.log`; require all tests passed and no compiler errors.

## Task 2: Playable scene, visuals and camera

**Files:** Create `Assets/Driving/Scripts/VehicleVisuals.cs`, `Assets/Driving/Scripts/TopDownCamera.cs`, `Assets/Driving/Scripts/DrivingHUD.cs`, `Assets/Driving/Editor/DrivingSceneBuilder.cs`, generated `Assets/Driving/Scenes/DrivingPlayground.unity` and materials.

**Interfaces:**
- `VehicleVisuals`: serialized WheelCollider[] and Transform[]; update wheel poses using GetWorldPose.
- `TopDownCamera`: serialized Transform target and Rigidbody targetBody; LateUpdate tracks target with fixed world heading and velocity look-ahead.
- `DrivingHUD`: serialized VehicleController vehicle; show SpeedKph and keyboard controls.
- `DrivingSceneBuilder.Build()`: public static editor entry point, creates and saves scene and build settings; can run via Unity `-executeMethod`.

- [x] Implement visual components and camera with 60-degree downward view, smoothing and configurable look-ahead. Add concise readable HUD.
- [x] Implement scene builder: 160 m square ground, markings, slalom cones, curve markers, collidable obstacles, light, camera and sedan. Assign every required reference; save generated assets and scene.
- [x] Execute builder twice through batch mode; assert one vehicle, four WheelCollider components, one camera, correct layer contacts and assigned references after reopening saved scene.
- [x] Open scene in graphical Unity and enter Play mode. Check legibility, suspension settling, wheel poses, movement, collisions, camera following and reset. Capture a screenshot if available.

## Task 3: Physical behaviour verification and handoff

**Files:** Create `Assets/Driving/Tests/Editor/VehiclePhysicsTests.cs`, `README.md`; adjust tuning in scene builder as required by test evidence.

**Interfaces:** Tests use VehicleController.SetInput and ResetVehicle with a generated vehicle, a ground collider and manually stepped physics. Scene builder supplies reproducible setup to tests through an editor assembly reference or a shared factory method.

- [x] Add physical scenario tests: settled car has finite pose and speed below 1 km/h; two seconds of throttle accelerates forward; braking reduces forward speed; steering under motion changes heading; reset restores starting pose. Record failures before adjusting implementation.
- [x] Add airborne scenario: vehicle placed above ground remains under gravity, with finite velocities and no spurious force that fixes its position in air.
- [x] Compare identical fixed-step runs grouped into 30 and 120 render frames per second; final speeds within 5%. Separately inspect camera smoothness in Play mode, since manual physics tests do not prove visual quality.
- [x] Run all Editor tests once after final changes; inspect XML results and logs, then run builder and reopen final scene. Report actual evidence and any unperformed checks.
- [x] Write Russian README with editor version, scene path, controls, tuning locations and first playtest prompts: weight, steering response, grip and recoverability of slide.
- [x] Open final scene in Unity and deliver file links plus test results. Explicitly leave subjective handling approval to the user's playtest.

## Execution choice

Recommended: inline execution by the current agent. These three tasks share vehicle interfaces and generated scene state; inline execution avoids repeated handoffs. Use subagents only if the user explicitly selects that method. Before implementation, obtain the user's review of this saved plan and their execution choice, as required by the planning skill.
