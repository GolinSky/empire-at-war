using System.Reflection;
using EmpireAtWar.Platform.Networking;

namespace EmpireAtWar.Tests.Editor
{
    /// <summary>
    /// Reflection into the pieces <see cref="OnlineMatchService"/> builds in its constructor: a private member of the
    /// piece held in the named service field.
    /// </summary>
    internal static class OnlineMatchServiceProbe
    {
        internal const string TRANSPORT = "_transport";
        internal const string RECONNECT_HOST = "_reconnectHost";
        internal const string RECONNECT_CLIENT = "_reconnectClient";
        private const BindingFlags PRIVATE = BindingFlags.Instance | BindingFlags.NonPublic;

        internal static T GetField<T>(OnlineMatchService online, string piece, string field)
        {
            object owner = Piece(online, piece);
            return (T)owner.GetType().GetField(field, PRIVATE).GetValue(owner);
        }

        internal static void SetField<T>(OnlineMatchService online, string piece, string field, T value)
        {
            object owner = Piece(online, piece);
            owner.GetType().GetField(field, PRIVATE).SetValue(owner, value);
        }

        internal static object Invoke(OnlineMatchService online, string piece, string method, params object[] arguments)
        {
            object owner = Piece(online, piece);
            return owner.GetType().GetMethod(method, PRIVATE).Invoke(owner, arguments);
        }

        private static object Piece(OnlineMatchService online, string piece) =>
            typeof(OnlineMatchService).GetField(piece, PRIVATE).GetValue(online);
    }
}
