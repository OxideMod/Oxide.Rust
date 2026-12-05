using System;

[Obsolete( "[Oxide] EncryptedValue<T> was removed from Rust, use the plain value instead. This shim will be removed on 2027-07-01")]
public struct EncryptedValue<T>
{
    private T _value;

    public T Get() => _value;

    public void Set(T newValue) => _value = newValue;

    public override string ToString() => _value?.ToString() ?? string.Empty;

    public static implicit operator T(EncryptedValue<T> encrypted) => encrypted._value;

    public static implicit operator EncryptedValue<T>(T value) => new EncryptedValue<T> { _value = value };
}

namespace Oxide.Plugins
{
    public static class RustExtensionMethods
    {
        [Obsolete("[Oxide] BasePlayer.userID is a ulong now, remove .Get(). This shim will be removed on 2027-07-01")]
        public static ulong Get(this ulong value) => value;

        [Obsolete( "[Oxide] EntityRealm.entityList is no longer a HiddenValue, remove .Get(). This shim will be removed on 2027-07-01")]
        public static ListDictionary<NetworkableId, BaseNetworkable> Get(this ListDictionary<NetworkableId, BaseNetworkable> list) => list;
    }
}
