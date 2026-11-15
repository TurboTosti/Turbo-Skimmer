using TurboSkimmer.Privacy;

namespace TurboSkimmer.Windows.Tests.Privacy;

internal sealed class MemoryPrivacyRegistry : IPrivacyRegistry
{
    public Dictionary<PrivacySetting, PrivacyValue?> Values { get; private set; } = [];
    public int Commits { get; private set; }
    public int Transactions { get; private set; }
    public int? FailWrite { get; set; }
    public bool FailRead { get; set; }
    public bool FailCommit { get; set; }
    public PrivacyValue? Read(PrivacySetting setting) => FailRead
        ? throw new UnauthorizedAccessException() : Values.GetValueOrDefault(setting);
    public IPrivacyTransaction BeginTransaction()
    {
        Transactions++;
        return new Transaction(this);
    }

    private sealed class Transaction(MemoryPrivacyRegistry owner) : IPrivacyTransaction
    {
        private readonly Dictionary<PrivacySetting, PrivacyValue?> _draft = new(owner.Values);
        private int _writes;
        public PrivacyValue? Read(PrivacySetting setting) => _draft.GetValueOrDefault(setting);
        public void Write(PrivacyWrite write)
        {
            if (++_writes == owner.FailWrite) throw new UnauthorizedAccessException();
            _draft[write.Setting] = write.Value;
        }
        public void Commit()
        {
            if (owner.FailCommit) throw new UnauthorizedAccessException();
            owner.Values = _draft;
            owner.Commits++;
        }
        public void Dispose() { }
    }
}

internal sealed class FailingPrivacyRegistry(IPrivacyRegistry inner, int failWrite) : IPrivacyRegistry
{
    public PrivacyValue? Read(PrivacySetting setting) => inner.Read(setting);
    public IPrivacyTransaction BeginTransaction() => new Transaction(inner.BeginTransaction(), failWrite);

    private sealed class Transaction(IPrivacyTransaction inner, int failWrite) : IPrivacyTransaction
    {
        private int _writes;
        public PrivacyValue? Read(PrivacySetting setting) => inner.Read(setting);
        public void Write(PrivacyWrite write)
        {
            if (++_writes == failWrite) throw new UnauthorizedAccessException("Injected registry failure.");
            inner.Write(write);
        }
        public void Commit() => inner.Commit();
        public void Dispose() => inner.Dispose();
    }
}
