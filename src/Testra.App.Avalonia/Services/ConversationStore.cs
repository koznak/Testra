using System.Text.Json;
using Testra.App.Avalonia.ViewModels;
using Testra.Application.Abstractions.Security;
using Testra.Application.Abstractions.System;

namespace Testra.App.Avalonia.Services;

public sealed class ConversationStore(IAppDataPathProvider paths, ISecretProtector protector)
{
    private string FileName(Guid id) => Path.Combine(paths.GetRootPath(), $"chat-{id:N}-v1.protected");

    public ChatTurn[]? Read(Guid id)
    {
        var file = new FileInfo(FileName(id));
        if (!file.Exists) return null;
        if (file.Length > 2_000_000) throw new InvalidDataException();
        return JsonSerializer.Deserialize<ChatTurn[]>(protector.Unprotect(File.ReadAllText(file.FullName)))
            ?.TakeLast(30).ToArray() ?? throw new InvalidDataException();
    }

    public void Save(Guid id, IEnumerable<ChatTurn>? turns)
    {
        var file = FileName(id);
        if (turns == null) { File.Delete(file); return; }
        // Limit serialized bytes as well as message count, keeping the newest contiguous history.
        var saved = new List<ChatTurn>();
        int remaining = 500_000;
        foreach (var turn in turns.Reverse().Take(30))
        {
            remaining -= JsonSerializer.SerializeToUtf8Bytes(turn).Length;
            if (remaining < 0) break;
            saved.Insert(0, turn);
        }
        var temp = file + "." + Guid.NewGuid().ToString("N");
        try
        {
            File.WriteAllText(temp, protector.Protect(JsonSerializer.Serialize(saved)));
            File.Move(temp, file, true);
        }
        finally { File.Delete(temp); }
    }
}
