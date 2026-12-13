using System;

namespace StorageCleaner.Core.Models
{
    public enum FileCategory
    {
        Temporary,
        Cache,
        Logs,
        Downloads,
        System,
        Application,
        EmptyFolder,
        DuplicateCandidate,
        UserData,
        Unknown
    }

    public enum SafetyLevel
    {
        SafeCandidate,
        ReviewRequired,
        Protected
    }
}
