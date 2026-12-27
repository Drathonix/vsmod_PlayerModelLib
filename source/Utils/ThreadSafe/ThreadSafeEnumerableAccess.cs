namespace PlayerModelLib.source.Utils.ThreadSafe;

public class ThreadSafeEnumerableAccess<T>
{
    private readonly ReaderWriterLockSlim _lock = new ReaderWriterLockSlim();
    private Func<IEnumerable<T>?> _getter;
    private Action<IList<T>?> _setter;

    public ThreadSafeEnumerableAccess(T[] defaultValue, Func<IEnumerable<T>?> getter, Action<IList<T>?> setter)
    {
        _getter = getter;
        _setter = setter;
        if(getter() == null)
        {
            setter(defaultValue);
        }
    }

    public IEnumerable<T> Get()
    {
        _lock.EnterReadLock();
        IEnumerable<T> value = _getter() ?? [];
        _lock.ExitReadLock();
        return value;
    }

    public int Count()
    {
        _lock.EnterReadLock();
        int count = _getter()?.Count() ?? 0;
        _lock.ExitReadLock();
        return count;
    }

    public void Set(IEnumerable<T> value)
    {
        T[] value2 = value.ToArray();
        _lock.EnterWriteLock();
        _setter(value2);
        _lock.ExitWriteLock();
    }
}
