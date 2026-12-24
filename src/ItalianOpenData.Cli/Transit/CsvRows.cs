namespace ItalianOpenData.Transit;

/// <summary>
/// Reads a CSV file one row at a time without making a text of each field: the stop times of a region are tens of
/// millions of them. A quote opens a quoted field only at its start; spaces around a field are dropped.
/// </summary>
/// <param name="separator">What stands between two fields: some publishers use a semicolon.</param>
internal sealed class CsvRows(TextReader reader, char separator = ',')
{
    /// <summary>A row longer than this has an unclosed quote: the file is broken.</summary>
    private const int MaxRow = 1 << 20;

    private readonly char[] _input = new char[1 << 16];
    private readonly List<int> _ends = [];
    private char[] _row = new char[1024];
    private int _position;
    private int _length;
    private int _used;

    public int Count => _ends.Count;

    /// <summary>A field of the current row; empty when the row is shorter.</summary>
    public ReadOnlySpan<char> this[int field] =>
        field < 0 || field >= _ends.Count ? default : _row.AsSpan(field == 0 ? 0 : _ends[field - 1], _ends[field] - (field == 0 ? 0 : _ends[field - 1])).Trim();

    /// <summary>The column with this name in the current row, the header; -1 when it is missing.</summary>
    public int Column(string name)
    {
        for (var i = 0; i < Count; i++)
        {
            if (this[i].Trim('\uFEFF').Trim().Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>Goes to the next row that is not blank; false at the end of the file.</summary>
    public bool Read()
    {
        _ends.Clear();
        _used = 0;
        var (quoted, started, begun) = (false, false, false); // started: the field has something; begun: the row does
        while (Next() is var c && c >= 0)
        {
            if (quoted)
            {
                if (c != '"')
                {
                    Add((char)c);
                }
                else if (Peek() == '"')
                {
                    _position++;
                    Add('"');
                }
                else
                {
                    quoted = false;
                }
            }
            else if (c == separator)
            {
                _ends.Add(_used);
                (started, begun) = (false, true);
            }
            else if (c == '\n')
            {
                if (begun)
                {
                    _ends.Add(_used);
                    return true;
                }
            }
            else if (c == '"' && !started)
            {
                (quoted, started, begun) = (true, true, true);
            }
            else if (c != '\r')
            {
                Add((char)c);
                started |= c != ' ';
                begun |= c != ' ';
            }
        }

        if (begun)
        {
            _ends.Add(_used);
        }

        return begun;
    }

    private int Peek() => Fill() ? _input[_position] : -1;

    private int Next() => Fill() ? _input[_position++] : -1;

    private bool Fill()
    {
        if (_position < _length)
        {
            return true;
        }

        (_position, _length) = (0, reader.Read(_input));
        return _length > 0;
    }

    private void Add(char c)
    {
        if (_used == _row.Length)
        {
            if (_used >= MaxRow)
            {
                throw new InvalidDataException("a row of the file never ends");
            }

            Array.Resize(ref _row, _used * 2);
        }

        _row[_used++] = c;
    }
}
