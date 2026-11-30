# SQLSpliceHighlight

See which part of your SQL a condition controls while you write a `Splice` call in Visual Studio. Place the caret in a condition and the extension outlines its corresponding `{…}` fragment.

[Dapper.Extensions on GitHub](https://github.com/ZeeLyn/Dapper.Extensions)

## Install

Install **SQLSpliceHighlight** from **Extensions > Manage Extensions**, or open the `.vsix` installer. The extension targets x64 Visual Studio 2022 version 17.1 and later, including Visual Studio 2026. Open a C# project that references Dapper.Extensions and import `Dapper.Extensions`.

## Use it

```csharp
using Dapper.Extensions;

var customerId = 42;
var descending = false;

var sql = @"SELECT Id, Name FROM Customers
WHERE 1 = 1 {AND Id = @CustomerId}
ORDER BY Name {DESC#ASC}"
    .Splice('#',
        customerId > 0,
        descending);
```

- Place the caret in `customerId > 0` to highlight `{AND Id = @CustomerId}`. `Splice` keeps that fragment when the condition is true.
- Place the caret in `descending` to highlight `{DESC#ASC}`. `Splice` uses `DESC` when the condition is true and `ASC` otherwise.
- `'#'` sets the branch separator. The default separator is `:`. Moving the caret to the separator argument or out of the call clears the outline.

The editor also supports lambda conditions, inline condition arrays, and SQL templates written as ordinary, verbatim, or raw string literals. In a project with C# 12 or later, you can write `.Splice('#', [customerId > 0, descending])`. Conditions before a spread element can still be mapped to SQL fragments. You can use a `const string` initialized with a literal in the same file. Highlighting requires a single literal the editor can locate in the current file.
