# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Project Overview

BarCrawl is a Unity 6 (6000.2.8f1) first-person drunk walking simulator using the Universal Render Pipeline (URP). The player controls a character whose movement is driven by body lean mechanics that simulate intoxication.

## Game Design Reference

Full game design document (game loop, systems, design principles): `Assets/Docs/GDD.md`

## Build & Run

This is a Unity project — there are no CLI build/test/lint commands. All building and playtesting is done through the Unity Editor. The Visual Studio solution (`BarCrawl.sln`) is used for C# editing and compilation.

## Architecture

### Core Gameplay System: PlayerController.cs

The single script `Assets/Scripts/PlayerController.cs` implements all player mechanics:

- **Lean Mechanism**: Body tilt on X/Y axes with inertia and recovery. Mouse input (pitch/yaw) feeds into lean, creating the drunk stumble feel.
- **Movement**: Driven by lean angle — the player drifts in the direction they're tilting. Camera pitch acts as a speed multiplier (looking down = faster).
- **Sobriety System**: A 0–1 float that scales all drunk effects (lean speed, head bob amplitude, recovery rate, turn responsiveness). 0 = wasted, 1 = sober.
- **Head Bob**: Walking oscillation with asymmetric gait (limp effect) and idle sway, all scaled by sobriety.
- **Camera Effects**: Roll tilt from lean angle, velocity-based stumble roll, smooth damping.
- **Visual Body Lean**: A child Capsule object rotates to visually match the lean angle.

Physics uses Rigidbody (frozen rotation) with CapsuleCollider. Movement is applied via `linearVelocity` lerping. Input uses Unity's new Input System.

### Scene Structure

`Assets/Scenes/SampleScene.unity` — Player object (with Camera child and Capsule child for visual lean), ground/environment objects, URP post-processing via `SampleSceneProfile.asset`.

## Key Dependencies (from Packages/manifest.json)

- Unity Input System 1.14.2
- URP 17.2.0
- AI Navigation 2.0.9
