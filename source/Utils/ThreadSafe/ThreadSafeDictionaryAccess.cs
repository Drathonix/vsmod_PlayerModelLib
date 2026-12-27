using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Text;

namespace PlayerModelLib.source.Utils.ThreadSafe;

public class ThreadSafeDictionaryAccess<TKey, TValue> where TKey : notnull
{
    private readonly ReaderWriterLockSlim _lock = new ReaderWriterLockSlim();
    private Func<Dictionary<TKey, TValue>> _getter;
    private Action<Dictionary<TKey, TValue>> _setter;

    public ThreadSafeDictionaryAccess(Dictionary<TKey, TValue> defaultValue, Func<Dictionary<TKey,TValue>> getter, Action<Dictionary<TKey,TValue>> setter)
    {
        _getter = getter;
        _setter = setter;
        if (getter() == null)
        {
            _setter(defaultValue);
        }
    }

    public IReadOnlyDictionary<TKey, TValue> Get()
    {
        _lock.EnterReadLock();
        Dictionary<TKey, TValue> value = _getter();
        _lock.ExitReadLock();
        return value;
    }

    public void Set(Dictionary<TKey, TValue> value)
    {
        _lock.EnterWriteLock();
        _setter(value);
        _lock.ExitWriteLock();
    }

    public int Count()
    {
        _lock.EnterReadLock();
        int count = _getter().Count;
        _lock.ExitReadLock();
        return count;
    }

    public bool TryGetValue(TKey key, [NotNullWhen(true)] out TValue? value)
    {
        _lock.EnterReadLock();
        bool result = _getter().TryGetValue(key, out value);
        _lock.ExitReadLock();
        return result;
    }

    public TValue? GetValue(TKey key)
    {
        _lock.EnterReadLock();
        _getter().TryGetValue(key, out var value);
        _lock.ExitReadLock();
        return value;
    }

    public void SetValue(TKey key, TValue value)
    {
        _lock.EnterWriteLock();
        _getter()[key] = value;
        _lock.ExitWriteLock();
    }

    public bool RemoveValue(TKey key)
    {
        _lock.EnterWriteLock();
        bool result = _getter().Remove(key);
        _lock.ExitWriteLock();
        return result;
    }
}
