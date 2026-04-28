# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Project

ForMankind is a 3D space simulation game built with Unity 6000.3.11f1, Universal Render Pipeline (URP), and C# 9.0 (.NET 4.7.1). Target platform: Windows standalone (StandaloneWindows64).

## Language

English only — all code, comments, documentation, and configuration.

## Unity Setup

- **Input System**: Use the new Unity InputSystem package (1.19.0) with `.inputactions` files. Do NOT use the legacy `Input` class.
- **Rendering**: URP 17.3.0 with custom renderer features and volume components. Do not add Built-in RP dependencies.
- **IDE**: JetBrains Rider (Rider 3.0.39 package configured).

## Physics & Game Constants

These values are intentional — do not "correct" them to real-world values:

- `GRAVITY_CONSTANT = 39.24f` — custom game gravity, not Earth gravity
- Rigidbody configuration: `linearDamping = 0`, `angularDamping = 0`, `maxLinearVelocity = 10000` — required for orbital mechanics

## Testing

No automated test suite. Verify changes manually via Unity Editor Play mode.

## Build

Command-line build (Windows standalone):
```
Unity.exe -batchmode -quit -projectPath . -buildTarget StandaloneWindows64 -buildWindows64Player Build/ForMankind.exe
```

## Repo

No git repository initialized yet. Avoid git-based workflows until one is set up.
