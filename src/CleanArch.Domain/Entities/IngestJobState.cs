namespace CleanArch.Domain.Entities;

public enum IngestJobState : byte { Pending = 0, Processing = 1, Done = 2, Failed = 3 }
