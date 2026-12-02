using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;

namespace UnderPressure.EditorTools
{
    /// <summary>
    /// Lets the Unity CLI (and anything else) drive Play mode with simulated input: all input goes to the Game view
    /// whether or not it has focus, and devices keep working while Unity is in the background (the CLI runs from a
    /// terminal, so the Editor is never the focused app). The catch: while Play mode runs, keys reach the game even
    /// when you're typing in another Editor window. Toggle it with Under Pressure → Debug → Input Always Goes To Game.
    /// It only changes the Input System's settings in memory, for this Editor; nothing is saved to the project.
    /// </summary>
    [InitializeOnLoad]
    public static class AutomationInput
    {
        const string Pref = "UnderPressure.InputAlwaysToGame";
        const string MenuPath = "Under Pressure/Debug/Input Always Goes To Game";

        static bool On => EditorPrefs.GetBool(Pref, true);

        static AutomationInput()
        {
            EditorApplication.delayCall += Apply;
            EditorApplication.playModeStateChanged += s => { if (s == PlayModeStateChange.EnteredPlayMode) Apply(); };
        }

        static void Apply()
        {
            var s = InputSystem.settings;
            if (s == null) return;
            if (On)
            {
                s.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
                s.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
                Application.runInBackground = true;
            }
            else
            {
                s.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.PointersAndKeyboardsRespectGameViewFocus;
                s.backgroundBehavior = InputSettings.BackgroundBehavior.ResetAndDisableNonBackgroundDevices;
            }
        }

        [MenuItem(MenuPath)]
        static void Toggle()
        {
            EditorPrefs.SetBool(Pref, !On);
            Apply();
            Debug.Log($"[UnderPressure] Input always goes to the Game view: {(On ? "ON" : "OFF")}");
        }

        [MenuItem(MenuPath, true)]
        static bool ToggleValidate()
        {
            Menu.SetChecked(MenuPath, On);
            return true;
        }
    }
}
