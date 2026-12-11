using System.Buffers.Text;
using System.Globalization;
using System.Text;
using Shelfwise.Catalog.Application.Abstractions;

namespace Shelfwise.Catalog.Application.Features.Batches;

/// <summary>Opaque keyset cursor: base64url of "expiryDate|batchId" of the last item on a page.</summary>
public static class BatchCursor
{
    public static string Encode(DateOnly expiryDate, Guid batchId)
    {
        var raw = $"{expiryDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}|{batchId:D}";
        return Base64Url.EncodeToString(Encoding.UTF8.GetBytes(raw));
    }

    public static bool TryDecode(string? cursor, out BatchCursorPosition? position)
    {
        position = null;
        if (string.IsNullOrEmpty(cursor))
            return false;

        try
        {
            var raw = Encoding.UTF8.GetString(Base64Url.DecodeFromChars(cursor));
            var parts = raw.Split('|');
            if (parts.Length != 2
                || !DateOnly.TryParseExact(parts[0], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
                || !Guid.TryParseExact(parts[1], "D", out var id))
                return false;

            position = new BatchCursorPosition(date, id);
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }
}
