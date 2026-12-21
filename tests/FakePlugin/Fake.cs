using System;

namespace BepInEx
{
    [AttributeUsage(AttributeTargets.Class)]
    public class BepInPlugin : Attribute
    {
        public BepInPlugin(string guid, string name, string version) { }
    }

    [AttributeUsage(AttributeTargets.Class, AllowMultiple = true)]
    public class BepInDependency : Attribute
    {
        public enum DependencyFlags { HardDependency = 1, SoftDependency = 2 }
        public BepInDependency(string guid, DependencyFlags flags = DependencyFlags.HardDependency) { }
        public BepInDependency(string guid, string minVersion) { }
    }

    [AttributeUsage(AttributeTargets.Class, AllowMultiple = true)]
    public class BepInProcess : Attribute
    {
        public BepInProcess(string name) { }
    }
}

namespace FakeMod
{
    [BepInEx.BepInPlugin("com.example.fake", "Fake Mod", "1.2.3")]
    [BepInEx.BepInDependency("com.example.needed")]
    [BepInEx.BepInDependency("com.example.optional", BepInEx.BepInDependency.DependencyFlags.SoftDependency)]
    [BepInEx.BepInDependency("com.example.versioned", "2.0.0")]
    [BepInEx.BepInProcess("mindovermagic.exe")]
    public class FakePlugin { }

    [BepInEx.BepInPlugin("com.example.other", "Other Game Mod", "0.1")]
    [BepInEx.BepInProcess("othergame.exe")]
    public class OtherGamePlugin { }
}
