# Filterwise

> 🛟 **Need help or found a bug?** Get support at [support.doodesch.de/filterwise](https://support.doodesch.de/filterwise).

Item filters for Schedule I: the item picker behind a storage filter's Add button, and filters for the Products
app on the phone.

## For mod authors

Put your items under your own heading in Filterwise's lists. Reference `Filterwise.Api.dll` or copy
`Filterwise.Api/Filterwise.cs` into your project. Without Filterwise installed, every call does nothing.

```csharp
using Filterwise.Api;

Filters.Heading("author.mymod", "strains", "My Strains", sortOrder: 100)
       .Item("mymod_haze_seed")
       .Members(() => MyRegister.KnownSeedIds());   // asked each time a filter window opens
```

Items no heading claims and no vanilla category fits go under "Other", at the end, folded shut.
