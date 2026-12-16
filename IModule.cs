using HarmonyLib;

namespace MoreThanLittleThings;

internal interface IModule
{
    string Name { get; }

    bool Enabled { get; }

    void Install(HarmonyLib.Harmony harmony);

    void OnGameStart(string modFolder);

    void Update();

    void OnSceneChanged(bool inGame);
}
