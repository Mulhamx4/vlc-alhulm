<div dir="rtl">

# VLC الحلم

واجهة جديدة بالكامل لمشغّل الوسائط، مبنية فوق محرّك VLC الأصلي (libvlc)،
ومطابقة لتصميم **[VLC Redesign](https://www.figma.com/community/file/1691465999134370980/vlc-redesign)** من Juxtopposed على Figma.
لكل نظام نسخة أصلية خاصة به تحافظ على لغة التصميم نفسها وتندمج مع النظام:

- **ويندوز** (متوفرة الآن): C# و WinUI 3، أزرار الإغلاق والتصغير والتكبير الأصلية في ويندوز، وخلفية Mica من Fluent.
- **ماك** (لاحقاً): Swift و SwiftUI و VLCKit، أزرار ماك الأصلية الثلاثة، و Liquid Glass.
- **لينكس**: لاحقاً.

![المكتبة مع المشغّل المصغّر](docs/screenshots/library.png)
![المشغّل](docs/screenshots/player.png)

## التحديثات من VLC

البرنامج لا ينسخ كود VLC، بل يستخدم محرّكه الرسمي من حزم NuGet التي تنشرها VideoLAN.
كل تعامل مع المحرّك موجود في ملف واحد فقط (`Engine/PlayerEngine.cs`)،
ولذلك تحديث المحرّك = تغيير رقم الإصدار فقط. يفتح Dependabot طلب التحديث تلقائياً كل أسبوع،
ويبنيه GitHub Actions قبل الدمج. التفاصيل في [docs/UPDATING-VLC.md](docs/UPDATING-VLC.md).

## البناء والتشغيل (ويندوز)

المتطلبات: Windows 10 (19041) أو أحدث، و .NET SDK 10.

</div>

```powershell
cd windows/src/VlcAlHulm
dotnet build -p:Platform=x64
dotnet run -p:Platform=x64
```

<div dir="rtl">

أو حمّل نسخة جاهزة من آخر تشغيل لـ **Windows** في تبويب Actions.

> ملاحظة: إذا كان مسار المجلد طويلاً جداً (أكثر من ~150 حرفاً) قد يفشل مترجم XAML
> بسبب حدّ 260 حرفاً في ويندوز. انسخ المستودع إلى مسار قصير مثل `C:\src`.

## اختصارات لوحة المفاتيح

| المفتاح | الوظيفة |
|---|---|
| Space | تشغيل / إيقاف مؤقت |
| ← / → | رجوع / تقديم 10 ثوانٍ |
| ↑ / ↓ | رفع / خفض الصوت |
| M | كتم الصوت |
| F أو F11 | ملء الشاشة، و Esc للخروج |
| N / P | الملف التالي / السابق |
| Ctrl+O | فتح ملف |
| Ctrl+N | فتح بث شبكي |

## الحقوق

- **التصميم**: [VLC Redesign](https://www.figma.com/community/file/1691465999134370980/vlc-redesign) من Juxtopposed، بترخيص [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/).
  الملفات المستخرجة منه موجودة في `design/`.
- **المحرّك**: libvlc و LibVLCSharp من VideoLAN، بترخيص LGPL-2.1.
- **كود هذا المشروع**: GPL-3.0 (انظر [LICENSE](LICENSE)).

هذا المشروع غير تابع لـ VideoLAN ولا معتمد منها. VLC علامة تجارية لـ VideoLAN.

</div>

---

# VLC الحلم ("VLC: the Dream")

A new interface for a media player, built on the real VLC engine (libvlc) and
matching Juxtopposed's **[VLC Redesign](https://www.figma.com/community/file/1691465999134370980/vlc-redesign)** Figma file.
Each OS gets its own native app with the same design language:

- **Windows** (available now): C# + WinUI 3, the real Windows caption buttons, Fluent Mica backdrop.
- **macOS** (next): Swift + SwiftUI + VLCKit, native traffic lights, Liquid Glass.
- **Linux**: later.

## Staying current with VLC

The app embeds VideoLAN's official engine from NuGet. Everything that talks to VLC
lives in one file, `windows/src/VlcAlHulm/Engine/PlayerEngine.cs`, so an engine
update is a version bump. Dependabot opens it weekly and CI builds it.
See [docs/UPDATING-VLC.md](docs/UPDATING-VLC.md).

## Build (Windows)

Windows 10 19041+ and the .NET 10 SDK:

```powershell
cd windows/src/VlcAlHulm
dotnet run -p:Platform=x64
```

Keep the clone in a short path: the XAML compiler fails when build paths pass
Windows' 260-character limit.

## Repository layout

| Path | What |
|---|---|
| `design/figma/` | The Figma file exported: node trees, frame renders, icons (SVG) |
| `design/tokens.json` | Colours, radii, typography taken from the Figma styles |
| `tools/gen_theme.py`, `tools/gen_icons.py` | Turn the tokens and SVGs into `Tokens.g.xaml` and `IconData.g.cs` |
| `windows/` | The WinUI 3 app |
| `macos/` | Placeholder for the macOS app |

## Credits and licences

- Design: [VLC Redesign](https://www.figma.com/community/file/1691465999134370980/vlc-redesign) by Juxtopposed, [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/).
- Engine: libvlc and LibVLCSharp by VideoLAN, LGPL-2.1.
- This project's code: GPL-3.0.

Not affiliated with or endorsed by VideoLAN. VLC is a trademark of VideoLAN.
