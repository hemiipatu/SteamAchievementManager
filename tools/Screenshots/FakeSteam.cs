using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using SAM.Screenshots;

// A stand-in for the parts of SAM.API that talk to Steam, with the same names and signatures,
// answering from DemoData instead. SAM's windows are compiled against it unchanged.
namespace SAM.API
{
    public static class Steam
    {
        public static string GetInstallPath() => DemoFiles.SteamRoot;
    }

    public class Client : IDisposable
    {
        public Wrappers.SteamUser012 SteamUser;
        public Wrappers.SteamUserStats013 SteamUserStats;
        public Wrappers.SteamApps001 SteamApps001;
        public Wrappers.SteamApps008 SteamApps008;

        private readonly List<ICallback> _Callbacks = new();
        private readonly Queue<(int Id, object Param)> _Pending = new();

        public void Initialize(long appId)
        {
            this.SteamUser = new Wrappers.SteamUser012();
            this.SteamUserStats = new Wrappers.SteamUserStats013(this, (uint)appId);
            this.SteamApps001 = new Wrappers.SteamApps001();
            this.SteamApps008 = new Wrappers.SteamApps008();
        }

        public TCallback CreateAndRegisterCallback<TCallback>()
            where TCallback : ICallback, new()
        {
            TCallback callback = new();
            this._Callbacks.Add(callback);
            return callback;
        }

        // Queues a callback for the next RunCallbacks, as Steam would.
        internal void Post<TParam>(int id, TParam param)
            where TParam : struct =>
            this._Pending.Enqueue((id, param));

        // Hands each queued callback to SAM through unmanaged memory, as Steam's own do.
        public void RunCallbacks(bool server)
        {
            while (this._Pending.Count > 0)
            {
                var (id, param) = this._Pending.Dequeue();
                IntPtr pointer = Marshal.AllocHGlobal(Marshal.SizeOf(param));
                try
                {
                    Marshal.StructureToPtr(param, pointer, false);
                    foreach (var callback in this._Callbacks.ToArray())
                    {
                        if (callback.Id == id && callback.IsServer == server)
                        {
                            callback.Run(pointer);
                        }
                    }
                }
                finally
                {
                    Marshal.FreeHGlobal(pointer);
                }
            }
        }

        public void Dispose()
        {
        }
    }
}

namespace SAM.API.Wrappers
{
    public class SteamUser012
    {
        public ulong GetSteamId() => DemoData.SteamId;
    }

    public class SteamApps001
    {
        public string GetAppData(uint appId, string key) => DemoData.AppData(appId, key);
    }

    public class SteamApps008
    {
        public bool IsSubscribedApp(uint gameId) => DemoData.Owns(gameId);

        public string GetCurrentGameLanguage() => "english";
    }

    public class SteamUserStats013
    {
        private readonly Client _Client;
        private readonly uint _AppId;

        internal SteamUserStats013(Client client, uint appId)
        {
            this._Client = client;
            this._AppId = appId;
        }

        public CallHandle RequestUserStats(ulong steamIdUser)
        {
            this._Client.Post(1101, new Types.UserStatsReceived
            {
                GameId = this._AppId,
                Result = 1,
                SteamIdUser = steamIdUser,
            });
            return (CallHandle)1;
        }

        public bool GetAchievementAndUnlockTime(string name, out bool isAchieved, out uint unlockTime) =>
            DemoData.AchievementState(this._AppId, name, out isAchieved, out unlockTime);

        public bool GetUserAchievementAndUnlockTime(ulong steamIdUser, string name, out bool isAchieved, out uint unlockTime) =>
            steamIdUser == DemoData.SourcePlayer
                ? DemoData.SourceState(this._AppId, name, out isAchieved, out unlockTime)
                : DemoData.AchievementState(this._AppId, name, out isAchieved, out unlockTime);

        public bool GetAchievement(string name, out bool isAchieved) =>
            DemoData.AchievementState(this._AppId, name, out isAchieved, out _);

        public bool GetStatValue(string name, out int value)
        {
            value = (int)DemoData.Stat(this._AppId, name);
            return true;
        }

        public bool GetStatValue(string name, out float value)
        {
            value = (float)DemoData.Stat(this._AppId, name);
            return true;
        }

        public bool SetStatValue(string name, int value) => true;

        public bool SetStatValue(string name, float value) => true;

        public bool SetAchievement(string name, bool state) => true;

        public bool StoreStats() => true;

        public bool ResetAllStats(bool achievementsToo) => true;
    }
}
