using System;
using System.Collections.Generic;
using System.Reflection;
using Oxide.Core;
using Oxide.Core.Plugins;
using Oxide.Game.Rust.Libraries;
using Ferrite;

namespace Oxide.Plugins
{
    public abstract class RustPlugin : CSharpPlugin
    {
        protected Command cmd = Interface.Oxide.GetLibrary<Command>();
        protected Game.Rust.Libraries.Rust rust = Interface.Oxide.GetLibrary<Game.Rust.Libraries.Rust>();
        protected Game.Rust.Libraries.Item Item = Interface.Oxide.GetLibrary<Game.Rust.Libraries.Item>();
        protected Player Player = Interface.Oxide.GetLibrary<Player>();
        protected Server Server = Interface.Oxide.GetLibrary<Server>();

        private sealed class OnlinePlayerTypeInfo
        {
            public ConstructorInfo Constructor;
            public FieldInfo PlayerField;
        }

        private readonly Dictionary<Type, OnlinePlayerTypeInfo> onlinePlayerTypeCache = new Dictionary<Type, OnlinePlayerTypeInfo>();

        public override void HandleAddedToManager(PluginManager manager)
        {
            foreach (FieldInfo field in GetType().GetFields(BindingFlags.NonPublic | BindingFlags.Instance))
            {
                if (field.GetCustomAttribute<OnlinePlayersAttribute>(true) != null)
                {
                    PluginFieldInfo pluginField = new PluginFieldInfo(this, field);
                    if (pluginField.GenericArguments.Length != 2 || pluginField.GenericArguments[0] != typeof(BasePlayer))
                    {
                        Puts($"The {field.Name} field is not a Hash with a BasePlayer key! (online players will not be tracked)");
                        continue;
                    }
                    if (!pluginField.LookupMethod("Add", pluginField.GenericArguments))
                    {
                        Puts($"The {field.Name} field does not support adding BasePlayer keys! (online players will not be tracked)");
                        continue;
                    }
                    if (!pluginField.LookupMethod("Remove", typeof(BasePlayer)))
                    {
                        Puts($"The {field.Name} field does not support removing BasePlayer keys! (online players will not be tracked)");
                        continue;
                    }
                    if (pluginField.GenericArguments[1].GetField("Player") == null)
                    {
                        Puts($"The {pluginField.GenericArguments[1].Name} class does not have a public Player field! (online players will not be tracked)");
                        continue;
                    }
                    if (!pluginField.HasValidConstructor(typeof(BasePlayer)))
                    {
                        Puts($"The {field.Name} field is using a class which contains no valid constructor (online players will not be tracked)");
                        continue;
                    }
                    onlinePlayerFields.Add(pluginField);
                }
            }

            foreach (MethodInfo method in GetType().GetMethods(BindingFlags.NonPublic | BindingFlags.Instance))
            {
                ConsoleCommandAttribute consoleCommand = method.GetCustomAttribute<ConsoleCommandAttribute>(true);
                if (consoleCommand != null)
                {
                    cmd.AddConsoleCommand(consoleCommand.Command, this, method.Name);
                    continue;
                }

                ChatCommandAttribute chatCommand = method.GetCustomAttribute<ChatCommandAttribute>(true);
                if (chatCommand != null)
                {
                    cmd.AddChatCommand(chatCommand.Command, this, method.Name);
                }
            }

            if (onlinePlayerFields.Count > 0)
            {
                foreach (BasePlayer player in BasePlayer.activePlayerList)
                {
                    AddOnlinePlayer(player);
                }
            }

            base.HandleAddedToManager(manager);
        }

        [HookMethod("OnPlayerConnected")]
        private void base_OnPlayerConnected(BasePlayer player) => AddOnlinePlayer(player);

        [HookMethod("OnPlayerDisconnected")]
        private void base_OnPlayerDisconnected(BasePlayer player, string reason)
        {
            // Delay removing player until OnPlayerDisconnected has fired in plugin
            NextTick(() =>
            {
                foreach (PluginFieldInfo pluginField in onlinePlayerFields)
                {
                    pluginField.Call("Remove", player);
                }
            });
        }

        private void AddOnlinePlayer(BasePlayer player)
        {
            foreach (PluginFieldInfo pluginField in onlinePlayerFields)
            {
                Type type = pluginField.GenericArguments[1];
                if (!onlinePlayerTypeCache.TryGetValue(type, out OnlinePlayerTypeInfo typeInfo))
                {
                    typeInfo = new OnlinePlayerTypeInfo
                    {
                        Constructor = type.GetConstructor(new[] { typeof(BasePlayer) }),
                        PlayerField = type.GetField("Player")
                    };
                    onlinePlayerTypeCache[type] = typeInfo;
                }

                object onlinePlayer = typeInfo.Constructor == null ? Activator.CreateInstance(type) : typeInfo.Constructor.Invoke(new object[] { player });
                typeInfo.PlayerField.SetValue(onlinePlayer, player);
                pluginField.Call("Add", player, onlinePlayer);
            }
        }

        /// <summary>
        /// Print a message to the players console log
        /// </summary>
        /// <param name="player"></param>
        /// <param name="format"></param>
        /// <param name="args"></param>
        protected void PrintToConsole(BasePlayer player, string format, params object[] args)
        {
            if (player?.net != null)
            {
                player.SendConsoleCommand("echo " + (args.Length > 0 ? string.Format(format, args) : format));
            }
        }

        /// <summary>
        /// Print a message to every players console log
        /// </summary>
        /// <param name="format"></param>
        /// <param name="args"></param>
        protected void PrintToConsole(string format, params object[] args)
        {
            if (BasePlayer.activePlayerList.Count >= 1)
            {
                ConsoleNetwork.BroadcastToAllClients("echo " + (args.Length > 0 ? string.Format(format, args) : format));
            }
        }

        /// <summary>
        /// Print a message to the players chat log
        /// </summary>
        /// <param name="player"></param>
        /// <param name="format"></param>
        /// <param name="args"></param>
        protected void PrintToChat(BasePlayer player, string format, params object[] args)
        {
            if (player?.net != null)
            {
                player.SendConsoleCommand("chat.add", 2, 0, args.Length > 0 ? string.Format(format, args) : format);
            }
        }

        /// <summary>
        /// Print a message to every players chat log
        /// </summary>
        /// <param name="format"></param>
        /// <param name="args"></param>
        protected void PrintToChat(string format, params object[] args)
        {
            if (BasePlayer.activePlayerList.Count >= 1)
            {
                ConsoleNetwork.BroadcastToAllClients("chat.add", 2, 0, args.Length > 0 ? string.Format(format, args) : format);
            }
        }

        /// <summary>
        /// Send a reply message in response to a console command
        /// </summary>
        /// <param name="arg"></param>
        /// <param name="format"></param>
        /// <param name="args"></param>
        protected void SendReply(ConsoleSystem.Arg arg, string format, params object[] args)
        {
            BasePlayer player = arg.Connection?.player as BasePlayer;
            string message = args.Length > 0 ? string.Format(format, args) : format;

            if (player?.net != null)
            {
                player.SendConsoleCommand("echo " + message);
                return;
            }

            Puts(message);
        }

        /// <summary>
        /// Send a reply message in response to a chat command
        /// </summary>
        /// <param name="player"></param>
        /// <param name="format"></param>
        /// <param name="args"></param>
        protected void SendReply(BasePlayer player, string format, params object[] args) => PrintToChat(player, format, args);

        /// <summary>
        /// Send a warning message in response to a console command
        /// </summary>
        /// <param name="arg"></param>
        /// <param name="format"></param>
        /// <param name="args"></param>
        protected void SendWarning(ConsoleSystem.Arg arg, string format, params object[] args)
        {
            BasePlayer player = arg.Connection?.player as BasePlayer;
            string message = args.Length > 0 ? string.Format(format, args) : format;

            if (player?.net != null)
            {
                player.SendConsoleCommand("echo " + message);
                return;
            }

            Debug.LogWarning(message);
        }

        /// <summary>
        /// Send an error message in response to a console command
        /// </summary>
        /// <param name="arg"></param>
        /// <param name="format"></param>
        /// <param name="args"></param>
        protected void SendError(ConsoleSystem.Arg arg, string format, params object[] args)
        {
            BasePlayer player = arg.Connection?.player as BasePlayer;
            string message = args.Length > 0 ? string.Format(format, args) : format;

            if (player?.net != null)
            {
                player.SendConsoleCommand("echo " + message);
                return;
            }

            Debug.LogError(message);
        }

        /// <summary>
        /// Forces the player to a specific position
        /// </summary>
        /// <param name="player"></param>
        /// <param name="destination"></param>
        protected void ForcePlayerPosition(BasePlayer player, Vector3 destination)
        {
            player.MovePosition(destination);

            if (!player.IsSpectating() || Vector3.Distance(player.transform.position, destination) > 25.0)
            {
                player.ClientRPC(RpcTarget.Player("ForcePositionTo", player), destination);
            }
            else
            {
                player.SendNetworkUpdate(BasePlayer.NetworkQueue.UpdateDistance);
            }
        }
    }
}
