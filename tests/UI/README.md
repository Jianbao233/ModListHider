# Headless production UI checks

Build the production project in Release first. This project references that DLL directly, creates the real controls in a separate Godot headless project, and loads only the supplied game SDK assembly for API capability detection. It does not initialize the game, load a profile, or operate the desktop.

Run with PowerShell:

    ./Run.ps1 -GodotExe '<Godot 4.5.1 Mono executable>' -SdkDirectory '<game SDK snapshot directory>'

The configuration singleton is redirected through reflection to tests/UI/work/config/hidden_mods.json before any writes. Godot uses the separate application data name ModListHiderUiTests.

Checks cover capability unavailable/available states, production toggle signals and persistence, settings restored when reopening the screen, duplicate attachment, explicit English and Chinese locale selection, and bounds at 1280×720, 1920×1080, and 2560×1440. The runner checks the copied production DLL SHA-256 and requires the successful completion marker. The test creates a list with a long mixed-language title, measures the eye and platform columns, resizes a row, and checks that covered clicks do not alter the saved choices. Bounds are measured on a synthetic control of each size; this is not a visual acceptance test of the game's own modding scene or theme.
