using System.Security.Cryptography;
using System.Text;

namespace AetherMUDStudio.Core;

public sealed record StageResult(string Path, string Hash);
public sealed record StagedRoom(RoomDocument Room, StageResult Stage);

public sealed class StageStore(StudioWorkspace workspace)
{
    public StageResult Save(RoomDocument room, string generated)
    {
        var path = workspace.StagePathFor(room.SourcePath);
        var root = Path.Combine(workspace.StagingRoot, "lib");
        if (!StudioWorkspace.IsUnder(path, root))
            throw new InvalidOperationException($"Refused: {path} is not inside the staging lib.");

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temporary, generated, new UTF8Encoding(false));
            using (var stream = new FileStream(temporary, FileMode.Open, FileAccess.Read, FileShare.Read))
                stream.Flush(true);
            File.Move(temporary, path, true);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
        return new StageResult(path, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(generated))));
    }

    public IReadOnlyList<StagedRoom> SaveChanged(IEnumerable<RoomDocument> rooms)
    {
        var staged = new List<StagedRoom>();
        foreach (var room in rooms.Where(room => room.HasStructuredChanges))
            staged.Add(new StagedRoom(room, Save(room, LpcRoomGenerator.Generate(room))));
        return staged;
    }

    public IReadOnlyList<StagedRoom> ListStagedRooms(IEnumerable<RoomDocument> rooms) =>
        rooms.Select(room => (Room: room, Path: workspace.StagePathFor(room.SourcePath)))
            .Where(item => File.Exists(item.Path))
            .Select(item => new StagedRoom(item.Room, new StageResult(item.Path, "")))
            .ToList();
}
