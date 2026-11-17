# گزارش جامع معماری `quantum-space-buddies` (QSB) و طرح توسعه و بازمعماری `OWDirectMP`

> **ماهیت سند**: مطالعه مهندسی و تحلیلی کدمنبع دو مخزن `quantum-space-buddies` (نسخه مرجع `1.5.1`) و `OWDirectMP` (نسخه `1.3.0` / پروتکل v3) جهت تدوین نقشه راه عملی، ماژولار و بومی‌شده برای گسترش `OWDirectMP` بدون قربانی کردن مزیت‌های معماری اختصاصی آن.

---

## فهرست مطالب
1. [خلاصه اجرایی و چشم‌انداز مقایسه معماری](#۱-خلاصه-اجرایی-و-چشمانداز-مقایسه-معماری)
2. [کالبدشکافی جامع `quantum-space-buddies` (QSB)](#۲-کالبدشکافی-جامع-quantum-space-buddies-qsb)
   - [۲.۱ ساختار راه‌حل `QSB.sln` (تمام ۸ پروژه، `Lib/` و CI/CD)](#۲۱-ساختار-راهحل-qsbsln-تمام-۸-پروژه-lib-و-cicd)
   - [۲.۲ هسته، بوت‌استرپ، کشف خودکار و مدیریت ۵ سطحی پچ‌های Harmony](#۲۲-هسته-بوتاسترپ-کشف-خودکار-و-مدیریت-۵-سطحی-پچهای-harmony)
   - [۲.۳ لایه شبکه، انتقال، پیام‌رسانی، اشیای قطعی و مالکیت توزیع‌شده](#۲۳-لایه-شبکه-انتقال-پیامرسانی-اشیای-قطعی-و-مالکیت-توزیعشده)
   - [۲.۴ چرخه نشست، وضعیت کلاینت/سرور، منوها، تنظیمات سرور و ذخیره‌سازی](#۲۴-چرخه-نشست-وضعیت-کلاینتسرور-منوها-تنظیمات-سرور-و-ذخیرهسازی)
   - [۲.۵ مختصات، سکتورها، بازیکنان، انیمیشن، شخصی‌سازی ظاهر، مرگ و احیا](#۲۵-مختصات-سکتورها-بازیکنان-انیمیشن-شخصیسازی-ظاهر-مرگ-و-احیا)
   - [۲.۶ سفینه، مدل موشک، ابزارها، برشته‌سازی مارشمالو و آیتم‌ها](#۲۶-سفینه-مدل-موشک-ابزارها-برشتهسازی-مارشمالو-و-آیتمها)
   - [۲.۷ چرخه زمان، ورودی، مجسمه، گزارش سفینه، دیالوگ و تریگرها](#۲۷-چرخه-زمان-ورودی-مجسمه-گزارش-سفینه-دیالوگ-و-تریگرها)
   - [۲.۸ اجرام کوانتومی، خطرات محیطی و مکانیک‌های تکمیلی دنیا](#۲۸-اجرام-کوانتومی-خطرات-محیطی-و-مکانیکهای-تکمیلی-دنیا)
   - [۲.۹ بسته الحاقی `EchoesOfTheEye` (تمام ۲۰ زیربخش) و پایان بازی `EyeOfTheUniverse` (تمام ۶ زیربخش)](#۲۹-بسته-الحاقی-echoesoftheeye-تمام-۲۰-زیربخش-و-پایان-بازی-eyeoftheuniverse-تمام-۶-زیربخش)
   - [۲.۱۰ صدا، رابط کاربری، بومی‌سازی، دیباگ، API عمومی و محدودیت‌های تأییدشده QSB](#۲۱۰-صدا-رابط-کاربری-بومیسازی-دیباگ-api-عمومی-و-محدودیتهای-تأییدشده-qsb)
3. [ممیزی کامل `OWDirectMP` و تحلیل تطبیقی با QSB](#۳-ممیزی-کامل-owdirectmp-و-تحلیل-تطبیقی-با-qsb)
4. [الگوی تطبیق معماری Listen-Server به Dedicated Server (`.NET 8`)](#۴-الگوی-تطبیق-معماری-listen-server-به-dedicated-server-net-8)
5. [نقشه بازمعماری ماژولار `OWDirectMP`](#۵-نقشه-بازمعماری-ماژولار-owdirectmp)
6. [نقشه راه اجرایی فازبندی‌شده (Phases 0–5)](#۶-نقشه-راه-اجرایی-فازبندی‌شده-phases-05)

---

## ۱. خلاصه اجرایی و چشم‌انداز مقایسه معماری

دو پروژه `quantum-space-buddies` (QSB) و `OWDirectMP` هر دو مسئله همگام‌سازی یک دنیای شبیه‌سازی‌شده با فیزیک نسبی و زمان‌محور را در **Outer Wilds** حل می‌کنند، اما از دو مسیر کاملاً متفاوت:

- **رویکرد `QSB`**: معماری **Listen-Server (Host-Client)** بر بستر **Mirror**، با تولید کد IL در زمان کامپایل (`MirrorWeaver`)، انتقال پیش‌فرض روی **Steamworks P2P** (از طریق ترفند `AppID 480` Spacewar و پردازش جانبی `SteamRerouter` برای حفظ DLC/دستاوردهای `AppID 753640`) و انتقال جایگزین UDP (`kcp2k`). بخش بزرگی از منطق همگام‌سازی QSB به جای فرض گرفتن یک سرور بی‌حالت، بر این بنا شده است که **میزبان (Host) خود یک کلاینت کامل Unity + Outer Wilds است** و بنابراین می‌تواند از `NetworkServer` و `NetworkIdentity`، صحنه کامل بازی، هوش مصنوعی دشمنان و سیستم‌های فیزیک استفاده مستقیم کند.
- **رویکرد `OWDirectMP`**: معماری **سرور اختصاصی مستقل (Dedicated Server)** روی `.NET 8` در توپولوژی ستاره‌ای، بدون هیچ‌گونه وابستگی به Steamworks، Epic Online Services یا Mirror، با اتصال مستقیم `IPv4:Port` روی سوکت خام TCP (`NoDelay = true`) و نرخ ارسال ۵۰ هرتز (`ProtocolConstants.TickRateHz = 50`). مزیت بنیادین `OWDirectMP` استقلال کامل از پلتفرم فروشنده (امکان میزبانی روی سرور ابری Ubuntu Linux از طریق `publish-ubuntu/` یا VPNهایی مثل Radmin/ZeroTier) و نوآوری‌های عمل‌گرایانه‌ای چون `AstroSyncHelper`، `ModelTemplateCache`، سفینه اشتراکی واقعی، `ModDebugBridge` و بات هوشمند `OWDirectMP.TestBot` است.

```
┌────────────────────────────────────────────────────────────────────────────┐
│                        مقایسه توپولوژی و جریان داده                       │
├─────────────────────────────────────┬──────────────────────────────────────┤
│         QSB (Listen-Server)         │     OWDirectMP (Dedicated Server)    │
├─────────────────────────────────────┼──────────────────────────────────────┤
│  [Host: Game + Mirror Server]       │   [OWDirectMP.Server (.NET 8, No OW)] │
│      ▲            ▲                 │     ▲            ▲            ▲      │
│      │ SteamP2P   │ kcp2k UDP       │     │ TCP v3     │ TCP v3     │ TCP  │
│      ▼ / IP       ▼                 │     ▼            ▼            ▼      │
│  [Client A]   [Client B]            │ [Mod A]      [Mod B]     [TestBot]   │
│  (Unity+OW)   (Unity+OW)            │ (Unity+OW)   (Unity+OW)  (Headless)  │
└─────────────────────────────────────┴──────────────────────────────────────┘
```

### نتیجه‌گیری راهبردی
`OWDirectMP` **نباید** به مدل Listen-Server یا Mirror/Steamworks تغییر ماهیت دهد؛ بلکه باید نقاط قوت منحصر‌به‌فرد خود (سرور اختصاصی `.NET 8`، اتصال مستقیم IP، `AstroSyncHelper`، `ModelTemplateCache`، سفینه اشتراکی واحد، پوشش اولیه خوب DreamWorld و زنجیره ابزارهای `TestProtocolV3` / `TestBot` / `ModDebugBridge`) را حفظ کند و هم‌زمان، الگوهای پخته QSB — به‌ویژه **تفکیک ماژولار**، **مسیرهای قطعی قبل از `unparent` + بررسی هش MD5**، **سد آماده‌باش ورود به حلقه (`ReadyBarrier`) + `OWTime.SetTimeScale`**، **جداسازی فایل ذخیره چندنفره**، **کپسوله‌سازی مالکیت و پچ‌های چرخه‌حیات‌محور**، و **پوشش سیستماتیک مکانیک‌های پایه و DLC** — را به صورت سازگار با سرور بدون‌یونیتی `.NET 8` در خود پیاده‌سازی کند.

---

## ۲. کالبدشکافی جامع `quantum-space-buddies` (QSB)

### ۲.۱ ساختار راه‌حل `QSB.sln` (تمام ۸ پروژه، `Lib/` و CI/CD)

فایل `QSB.sln` شامل **۸ پروژه `.csproj`** و پوشه کتابخانه‌های خارجی `Lib/` (شامل `Mirror.dll`، `Mirror.Components.dll`، `Mirror.Transports.dll`، `kcp2k.dll`، `Telepathy.dll`، `com.rlabrecque.steamworks.net.dll` و `UniTask.dll`) است. همچنین پوشه `Asset Source Files/` شامل فایل منبع سه‌بعدی `player-simulation-model.blend` و پوشه `.github/` شامل قالب‌های Issue و دو گردش‌کار CI/CD (`build.yaml` و `release.yml` با بیلد روی `windows-latest` و بسته‌بندی خروجی `QSB-NH/bin/Release` به شکل `Raicuparta.QuantumSpaceBuddies.zip`) هستند.

| # | پروژه | هدف کامپایل / خروجی | مسئولیت و جزئیات فنی |
|---|---|---|---|
| ۱ | `QSB\QSB.csproj` | `net48` / `AllowUnsafeBlocks=true` / `LangVersion latest` | هسته اصلی مود OWML (`Raicuparta.QuantumSpaceBuddies` v`1.5.1`)؛ وابسته به `OuterWildsGameLibs` (`1.1.16.1372`) و `OWML` (`2.16.1`). در رویداد `PostBuildEvent` ابزار `MirrorWeaver` را روی `QSB.dll` اجرا می‌کند و باندل‌ها/ترجمه‌ها/دارایی‌ها را کپی می‌کند. |
| ۲ | `MirrorWeaver\MirrorWeaver.csproj` | ابزار CLI پس‌ساخت | نسخه سفارشی‌سازی‌شده IL Weaver برای Mirror (`Program.cs`، `Weaver\*`، `FindFieldsGeneric.cs`، `QSBReaderWriterProcessor.cs`). بدون نیاز به Unity Editor، متدهای `NetworkWriter.Write<T>` و `NetworkReader.Read<T>` (حتی در کلاس‌های ژنریک مانند `QSBMessage<D>` و `BaseVariableSyncer<T>`) و کدهای RPC/`SyncVar` را به IL باینری تزریق می‌کند. |
| ۳ | `SteamTransport\SteamTransport.csproj` | کتابخانه انتقال Mirror | پیاده‌سازی سفارشی `Mirror.Transport` (`SteamTransport.cs`، `Server.cs`، `Client.cs`، `Util.cs`) بر پایه `ISteamNetworkingSockets` استیم. از اتصال P2P با `SteamID64` و همچنین اتصال IP مستقیم از طریق `TestIpAddress` (`ConnectByIPAddress`) و شبیه‌سازی خطای شبکه (`DoFakeNetworkErrors`) پشتیبانی می‌کند. |
| ۴ | `SteamRerouter\SteamRerouter.csproj` | پروکسی دوطرفه (`ModSide` + `ExeSide`) | چون QSB برای امکان بازی بین Steam/Epic/Gamepass بازی را موقتاً تحت `AppID 480` (Spacewar) مقداردهی می‌کند، `ModSide\Interop.cs` پردازش جداگانه `SteamRerouter.exe` (`ExeSide\Program.cs`) را تحت `AppID 753640` واقعی Outer Wilds اجرا می‌کند تا مالکیت DLC (`1622100U`) خوانده شده و دستاوردهای استیم (`Patches.cs`) همچنان باز شوند. |
| ۵ | `QSBPatcher\QSBPatcher.csproj` | Pre-launch Patcher (`QSBPatcher.exe`) | از طریق فیلد `"patcher": "QSBPatcher.exe"` در `manifest.json` قبل از اجرای بازی توسط OWML اجرا شده و `com.rlabrecque.steamworks.net.dll` را در مسیر `<Game>_Data\Managed\` کپی می‌کند. |
| ۶ | `QSB-NH\QSB-NH.csproj` | افزونه سازگاری New Horizons | DLL جداگانه (`QSBNH.QSBNH`) که تنها در صورت نصب بودن `xen.NewHorizons` توسط `QSBCore.CheckNewHorizons()` بارگذاری می‌شود؛ شامل `QSBNH.cs`، `WarpManager.cs`، `Patches\*`، `QuantumPlanetManager.cs` و `QSBQuantumPlanet.cs` برای سیستم‌های ستاره‌ای سفارشی و سیاره‌های کوانتومی NH. |
| ۷ | `APITestMod\APITestMod.csproj` | مود نمونه آزمایش API | مود مصرف‌کننده مستقل (`APITestMod.cs`, `IQSBAPI.cs`, `manifest.json`) که نحوه دریافت و استفاده از `IQSBAPI` را اعتبارسنجی می‌کند. |
| ۸ | `SteamTransportTest\SteamTransportTest.csproj` | ابزار تست مستقل | برنامه کنسولی مستقل (`Program.cs` همراه با `steam_api64.dll` و `UnityEngine.CoreModule.dll`) برای آزمایش `SteamTransport` خارج از محیط کامل Outer Wilds. |

---

### ۲.۲ هسته، بوت‌استرپ، کشف خودکار و مدیریت ۵ سطحی پچ‌های Harmony

شمارش مستقیم با `Get-ChildItem -Directory` تأیید می‌کند که پوشه `QSB\` دقیقاً شامل **۴۹ زیرپوشه** به علاوه **۷ فایل C# در ریشه** است:
- **فایل‌های ریشه `QSB\`**: `QSBCore.cs`، `QSBNetworkManager.cs`، `QSBSceneManager.cs`، `GameVendor.cs`، `Ghostbuster.cs`، `GetAttachedOWRigidbodyPatch.cs` و `TeleportingPlanetsPatch.cs`.

الگوی معماری هسته QSB بر **کشف خودکار مبتنی بر بازتاب (Reflection Auto-Discovery)** و **انزوای چرخه حیات پچ‌ها** استوار است:

1. **تشخیص فروشگاه و مقداردهی اولیه (`QSBCore.cs`, `GameVendor.cs`)**:
   - متد `QSBCore.DetermineGameVendor()` نوع اسمبلی `AstroObject` را برای وجود `EpicEntitlementRetriever`، `SteamEntitlementRetriever` یا `MSStoreEntitlementRetriever` بررسی می‌کند (`GameVendor.Epic | Steam | Gamepass`).
   - در حالت Steam، ابتدا `SteamRerouter` وضعیت DLC را کش می‌کند، سپس `SteamAPI.Shutdown()` فراخوانی شده و با `SteamAppId=480` مجدداً راه‌اندازی می‌شود تا تمام پلتفرم‌ها به یک شبکه P2P مشترک متصل شوند.
2. **تزریق وابستگی سبک (`IAddComponentOnStart`)**:
   - ابزار `Extensions.GetDerivedTypes()` در `QSB\Utility\Extensions.cs` تمام اسمبلی‌های ثبت‌شده (`QSB.dll`، `QSB-NH.dll` و مادهای وابسته) را به ترتیب الفبایی قطعی `FullName` اسکن می‌کند.
   - در `QSBCore.Start()` تمام کلاس‌های غیرانتزاعی پیاده‌ساز `IAddComponentOnStart` روی `GameObject` مربوط به `QSBCore` افزوده می‌شوند و `QSBWorldSync.Managers` به‌طور خودکار با تمام `WorldObjectManager`ها پر می‌شود. این الگو عملاً نیاز به ثبت دستی ۳۰+ منیجر در یک کلاس مرکزی را حذف کرده است.
3. **مدیریت ۵ فازی پچ‌های Harmony (`QSB\Patches\`)**:
   - به جای فعال بودن همیشگی همه پچ‌ها، `QSBPatchManager` هر زیرکلاس `QSBPatch` را در یکی از ۵ نمونه مجزای `Harmony` بر اساس `QSBPatchTypes` دسته‌بندی می‌کند:
     1. `OnModStart`: از لحظه `QSBCore.Awake()` فعال است (مانند `PlayerDataPatches`، `TitleScreenManagerPatchesCommon`، `GetAttachedOWRigidbodyPatch` برای جلوگیری از کرش در `OWRigidbody` و `TeleportingPlanetsPatch` برای رهگیری تله‌پورت غیرعادی سیاره‌ها).
     2. `OnClientConnect`: هنگام اتصال کلاینت فعال و با قطع اتصال (`OnStopClient`) **Unpatch** می‌شود تا حالت تک‌نفره کاملاً بکر بماند.
     3. `OnServerClientConnect`: تنها زمانی که بازیکن میزبان (`Host`) است اعمال می‌شود (مانند کنترل اسپان شهاب‌سنگ‌ها در `ServerMeteorPatches`).
     4. `OnNonServerClientConnect`: تنها برای کلاینت‌های غیرمیزبان اعمال می‌شود (مانند غیرفعال‌سازی شبیه‌سازی محلی گیزِرها یا فروپاشی سنگ‌های Brittle Hollow).
     5. `RespawnTime`: فقط هنگام مرگ موقت بازیکن و باز شدن نقشه رصدخانه اعمال و پس از احیا حذف می‌شود.
   - علاوه بر این، `QSBPatch.PatchVendor` امکان پچ‌گذاری اختصاصی بر اساس فروشگاه (`GameVendor`) را می‌دهد و پرچم استاتیک `QSBPatch.Remote` هنگام اجرای پیام‌های دریافتی از شبکه `true` می‌شود تا پچ‌های Postfix باعث بازارسال حلقه‌ای (Echo Loop) نشوند.
4. **مدیریت رویدادهای صحنه (`QSBSceneManager.cs`)**:
   - رویدادهای `LoadManager.OnStartSceneLoad` و `OnCompleteSceneLoad` را به سیگنال‌های دقیق `OnPreSceneLoad` (قبل از `OnDestroy`)، `OnPostSceneLoad` (بعد از `Awake` و پیش از `Start`) و `OnUniverseSceneLoaded` (برای `OWScene.SolarSystem` و `OWScene.EyeOfTheUniverse`) نگاشت می‌کند.
5. **پاک‌سازی ارواح نشست (`Ghostbuster.cs`)**:
   - روی میزبان هر ۶۰ فریم `QSBPlayerManager.PlayerList` را با `NetworkServer.connections` تطبیق داده و آبجکت‌های یتیم بدون اتصال معتبر را نابود می‌کند.

---

### ۲.۳ لایه شبکه، انتقال، پیام‌رسانی، اشیای قطعی و مالکیت توزیع‌شده

این لایه ستون فقرات ارتباطی QSB است و از چهار زیرسیستم مکمل تشکیل می‌شود:

| زیرسیستم / پوشه | کلاس‌های کلیدی | مکانیسم و الگو |
|---|---|---|
| **مدیریت شبکه و انتقال** (`QSBNetworkManager.cs`, `SteamTransport/`) | `QSBNetworkManager`, `SteamTransport`, `KcpTransport`, `LatencySimulation` | پیش‌فرض از `SteamTransport` استفاده می‌کند و در صورت فعال بودن `useKcpTransport` به `kcp2k.KcpTransport` (پورت پیش‌فرض `7777`) سوئیچ می‌کند. در حالت `DebugSettings.LatencySimulation > 0` روی لایه انتقال پوشاننده شبیه‌ساز تاخیر قرار می‌گیرد. همچنین آبجکت‌های شبکه پویا (`NetworkShip`, `NetworkProbe`, `NetworkOrb`, `NetworkAngler`, `NetworkJellyfish`, `NetworkOccasional`, `NetworkRaft`, `NetworkEclipseDoor`, `NetworkEclipseElevator`, `NetworkGhostAirlock`, `NetworkShipModule`, `NetworkShipLeg`, `NetworkModelShip`, `NetworkStationaryProbeLauncher`) در `Awake` از `qsb_empty` ساخته و ثبت می‌شوند. |
| **گذرگاه پیام چندریختی** (`QSB\Messaging\`) | `QSBMessage`, `QSBMessage<D>`, `QSBWorldObjectMessage<T>`, `QSBMessageManager`, `OWEvents` | `QSBMessageManager` تمام زیرکلاس‌های `QSBMessage` را کشف و با هش `type.FullName.GetStableHashCode()` کدگذاری می‌کند. هنگام دریافت در `Wrapper`، نمونه بدون اجرای سازنده از طریق `FormatterServices.GetUninitializedObject` ساخته شده و سپس `Deserialize` می‌شود. فیلدهای `From` و `To` (`uint.MaxValue` برای همه، `0` برای میزبان، یا `netId` مشخص) مسیریابی را کنترل می‌کنند و در سمت گیرنده با `QSBPatch.Remote = true` متد `OnReceiveRemote()` یا `OnReceiveLocal()` را صدا می‌زنند. `QSBWorldObjectMessage<T>` نیز دریافت پیام را تا `QSBWorldSync.AllObjectsReady` نگه می‌دارد و به‌صورت خودکار `ObjectId` را به `WorldObject<T>` تبدیل می‌کند. |
| **جریان‌های پیوسته و متغیرها** (`Utility\QSBNetworkBehaviour.cs`, `Utility\VariableSync\`) | `QSBNetworkBehaviour`, `BaseVariableSyncer<T>`, `Bool/Float/Vector3VariableSyncer` | با نرخ `SendInterval` (پیش‌فرض `0.1s` یا `0.05s`) در مالک (`isOwned`) متد `HasChanged()` را بررسی کرده، با `NetworkWriterPool.Get()` سریال‌سازی می‌کند و با `[Command]` به سرور و سپس `[ClientRpc(includeOwner = false)]` به سایرین می‌فرستد. سرور آخرین داده را در `_lastKnownData` نگه می‌دارد تا برای بازیکن تازه‌وارد via `[TargetRpc]` (`SendInitialState`) ارسال شود. |
| **اشیای قطعی و لینک‌شده** (`QSB\WorldSync\`, `Utility\Deterministic\`, `Utility\LinkedWorldObject\`) | `QSBWorldSync`, `WorldObject<T>`, `WorldObjectManager`, `DeterministicManager`, `DeterministicRigidbodyPatches`, `HashErrorAnalysis`, `LinkedWorldObject<T, NB>` | چون `OWRigidbody.Awake()` والد شیء را حذف (`unparent`) می‌کند و مسیر سلسله‌مراتبی را از بین می‌برد، `DeterministicRigidbodyPatches` در `OnPreSceneLoad` فعال شده و `(SiblingIndex, Parent)` اصلی را در `ParentCache` ذخیره و `unparent` را تا `Start()` به تعویق می‌اندازد. سپس `SortDeterministic()` اشیا را با `DeterministicPath()` مرتب و `ObjectId` یکتا تخصیص می‌دهد. پس از ساخت، MD5 فهرست نوع‌های هر منیجر (`ManagerHashes`) به میزبان فرستاده می‌شود (`WorldObjectsHashMessage`)؛ در صورت عدم تطابق، `HashErrorAnalysis` مسیرهای جامانده/اضافی را لاگ کرده و کلاینت با `PlayerKickMessage` اخراج می‌شود. برای اشیایی که به کنترل پیوسته Mirror نیاز دارند، `LinkedWorldObject` یک `NetworkIdentity` سمت میزبان اسپان کرده و از طریق `LinkMessage` / `RequestLinksMessage` به `ObjectId` متصل می‌کند. |
| **مالکیت توزیع‌شده** (`QSB\OwnershipSync\`) | `OwnershipManager`, `OwnedWorldObject<T>`, `OwnerQueueMessage` | میزبان برای هر `NetworkIdentity` یک صف اولویت (`_ownerQueue`) نگه می‌دارد. کلاینت‌ها با `OwnerQueueAction` (`Add`, `Remove`, `Force`) درخواست مالکیت می‌کنند و نفر اول صف `AssignClientAuthority` را می‌گیرد؛ با قطع اتصال نفر اول، مالکیت به‌طور خودکار به نفر بعدی صف می‌رسد. در لایه `WorldObject` نیز `OwnedWorldObject<T>` این مفهوم را برای منطق غیر-Mirror پیاده می‌کند. |

---

### ۲.۴ چرخه نشست، وضعیت کلاینت/سرور، منوها، تنظیمات سرور و ذخیره‌سازی

QSB تجربه اتصال را مستقیماً در منوهای اصلی بازی با تضمین همگام‌سازی کامل پیش از شروع حلقه ادغام کرده است:

- **ماشین وضعیت هماهنگ (`QSB\ClientServerStateSync\`)**:
  - `ServerStateManager` وضعیت‌هایی چون `NotLoaded`، `Credits`، `InSolarSystem`، `InEye`، `WaitingForAllPlayersToDie`، `WaitingForAllPlayersToReady` و `InStatueCutscene` را مدیریت می‌کند.
  - `ClientStateManager` وضعیت‌های کلاینت (`NotLoaded`، `InTitleScreen`، `AliveInSolarSystem`، `DeadInSolarSystem`، `AliveInEye`، `WaitingForOthersToBeReady`، `WatchingLongCredits`، `WatchingShortCredits`) را گزارش می‌دهد.
  - **سد آماده‌باش (Ready Barrier)**: هنگام ریست حلقه یا پرش به `EyeOfTheUniverse`، هیچ‌کس پیش از بارگذاری کامل همه کلاینت‌ها زمان بازی را به جلو نمی‌برد؛ میزبان در `WaitingForAllPlayersToReady` منتظر می‌ماند تا تمام اعضای `QSBPlayerManager.PlayerList` آماده شوند و سپس `StartLoopMessage` و `ServerStateMessage` را صادر می‌کند.
- **منوها و پروفایل (`QSB\Menus\`)**:
  - `MenuManager` دکمه‌های `OPEN TO MULTIPLAYER` و `CONNECT TO MULTIPLAYER` را به صفحه عنوان اضافه و در منوی Pause گزینه Quit را با `Disconnect` / `Stop Hosting` جایگزین می‌کند.
  - `PreflightChecklistAdjustment` هر ۵ گزینه `FreezeTime*` (`Translating`, `ShipLog`, `Conversations`, `Translator`, `Dialogue`) را در تنظیمات بازی غیرفعال می‌کند تا کلاینت‌ها به‌صورت محلی زمان را متوقف نکنند.
- **اعتبارسنجی ورود (`PlayerJoinMessage`, `PlayerKickMessage`)**:
  - هنگام ورود، کلاینت نسخه `QSBVersion`، `GameVersion`، وضعیت `DlcInstalled`، `EyeState <= Observatory`، وضعیت `NewHorizonsInstalled` و هش مادهای غیراضطرابی (`AddonHashes`) را ارسال می‌کند و در صورت ناسازگاری با پیام بومی‌شده اخراج می‌شود.
- **جداسازی فایل ذخیره و انتقال وضعیت پایه (`QSB\SaveSync\`)**:
  - `QSBStandaloneProfileManager` فایل ذخیره جداگانه `data_mult.owsave` (و `QSBMSStoreProfileManager` ذخیره `QSBX1SaveData.gameMultSave` در Gamepass) را مدیریت می‌کند و `PlayerDataPatches` تمامی خواندن/نوشتن‌های ذخیره تک‌نفره را به آن هدایت می‌کند تا پیشرفت بازی تک‌نفره بازیکن هرگز خراب نشود.
  - هنگام ورود کلاینت از صفحه عنوان، `RequestGameStateMessage` باعث ارسال `GameStateMessage` (شامل `warpedToTheEye`، `secondsRemainingOnWarp`، `LAUNCH_CODES_GIVEN`، `loopCount`، `knownFrequencies`، `knownSignals`، `reducedFrights`، `IsLoopAfterStatue`، `StatueRotation`، مختصات اولیه) به همراه تمام `ShipLogFactSaveMessage`ها و `PersistentConditionMessage`ها می‌شود؛ سپس کلاینت ذخیره موقت را بازنویسی و صحنه مقصد را بارگذاری می‌کند.
- **تنظیمات تحمیلی میزبان (`QSB\ServerSettings\`)**:
  - `ServerSettingsManager` از طریق `ServerSettingsMessage` گزینه‌های نمایشی/حفظ اسرار (`ShowPlayerNames` و `AlwaysShowPlanetIcons`) میزبان را روی تمام کلاینت‌ها اعمال می‌کند.

---

### ۲.۵ مختصات، سکتورها، بازیکنان، انیمیشن، شخصی‌سازی ظاهر، مرگ و احیا

- **همگام‌سازی تبدیل‌ها و سکتورها (`QSB\Syncs\`, `QSB\SectorSync\`, `QSB\Utility\RelativeTransformUtil.cs`)**:
  - سلسله‌مراتب `QSBNetworkTransform` -> `SyncBase` -> `BaseSectoredSync` -> `SectoredTransformSync` / `SectoredRigidbodySync` (و همتایان `Unsectored*`) تبدیل‌های موقعیت، چرخش، سرعت خطی و سرعت زاویه‌ای را نسبت به نزدیک‌ترین یا اولویت‌دارترین `QSBSector` محاسبه می‌کند (امتیاز `sqrDistance + radius^2 + sqrVelocity` با بازه نمونه‌برداری `0.4s` در `QSBSectorManager`).
  - برای سکوها و آسانسورهایی که فاقد `Sector` بومی هستند (مانند حلقه چرخان `TimeLoopRing_Body`، آسانسورهای Timber Hearth، قایق‌های Stranger/DreamWorld، آسانسورهای قفسی، آسانسور زندانی `PrisonCellElevator`، محورهای `BlackHoleForgePivot` و کاوشگر OPC)، `QSBSectorManager.CreateFakeSectors()` حجم‌های مصنوعی `FakeSector` می‌سازد.
  - درونیابی با `Vector3.SmoothDamp` و `QuaternionHelper.SmoothDamp` (`SmoothTime = 0.1f`) انجام می‌شود و در پرش‌های ناگهانی (`DistanceChangeThreshold` پیش‌فرض `5m` و برای کاوشگر `10m`) فوراً Snap می‌شود.
  - همچنین `OccasionalManager` و `OccasionalTransformSync` (`SendInterval = 20f`, Reliable) اجرام پویا ولی کم‌تغییر مانند Orbital Probe Cannon، لاشه‌ها و جزایر Giant's Deep را نسبت به Giant's Deep بازتنظیم می‌کنند.
  - `QSBNetworkTransformChild` تبدیل‌های محلی (`localPosition`/`localRotation`) فرزندان مثل دوربین (`_networkCameraRoot`) و اجزای چوب مارشمالو را منتقل می‌کند.
- **ثبت بازیکن و بدنه (`QSB\Player\`, `QSB\PlayerBodySetup\`)**:
  - `QSBPlayerManager` و کلاس جزئی `PlayerInfo` (دارای `PlayerInfoParts\Body.cs`, `Animation.cs`, `Tools.cs`, `LocalTools.cs`, `Conversation.cs`, `DreamWorld.cs`) وضعیت و موقعیت منطقه‌ای (`EnterLeaveMessage`: ماه کوانتومی، کشتی، شنل مخفی‌کننده، Dark Bramble، DreamWorld) را نگه می‌دارند.
  - `LocalPlayerCreation` به دوربین، بدنه و ابزارهای بازیکن محلی متصل می‌شود؛ `RemotePlayerCreation` مدل `REMOTE_Player_Body.prefab` را ساخته و با `ShaderReplacer`، `FontReplacer`، `QSBDopplerFixer`، `QSBDitheringAnimator` و `DreamWorldSpawnAnimator` آماده می‌کند؛ هنگام ورود/خروج نیز `JoinLeaveSingularity` افکت چاله سیاه/سفید نمایش می‌دهد.
  - `VolumePatches` با ایزولاسیون `REMOTE_PlayerDetector`، `REMOTE_CameraDetector` و `REMOTE_ProbeDetector` مانع فعال‌سازی اشتباه حجم‌های کشنده/تله‌پورت (`ElectricityVolume`, `DreamWarpVolume`, `NomaiWarpPlatform`, `VanishVolume`) می‌شود، در حالی که `RemotePlayerFluidDetector` پاشش آب/شن/ابر را شبیه‌سازی می‌کند و `RemotePlayerRulesetDetector` قوانین سیاره‌ای را می‌خواند.
- **انیمیشن، سر، لباس و شخصی‌سازی (`QSB\Animation\`, `QSB\BodyCustomization\`)**:
  - `QSB\Animation\Player\`: `AnimatorMirror` پارامترهای `VisibleAnimator` بازیکن محلی را روی `InvisibleAnimator` و `NetworkAnimator` آینه‌سازی می‌کند (با نرم‌سازی `0.05s` برای پارامترهای شناور در سمت گیرنده). `PlayerAnimControllerPatches` وزن لایه‌های انیماتور را هنگام تعویض لباس فضانوردی (`PlayerSuitMessage`) حفظ می‌کند. `HelmetAnimator` کلاه را با `QSBDitheringAnimator` در `0.5s` محو/ظاهر می‌سازد (`PlayerHelmetMessage`). `PlayerHeadRotationSync` در `LateUpdate()` استخوان `HumanBodyBones.Head` را بر اساس زاویه واقعی `Player.CameraBody.transform` می‌چرخاند. `JetpackAccelerationSync` شتاب رانش را با `Vector3VariableSyncer` منتقل کرده تا شعله، ذرات و صدا بازتولید شوند.
  - `QSB\Animation\NPC\`: `CharacterAnimManager`، `QSBSolanumAnimController` و `CharacterAnimationPatches` انیمیشن و IK شخصیت‌های NPC (از جمله Solanum و مسافران) را همگام می‌کنند.
  - `QSB\BodyCustomization\`: `BodyCustomizer` باندل `qsb_skins` را بارگذاری کرده و ۱۸ نوع پوست سر (Albedo + Normal) و ۹ رنگ بافت جت‌پک را بر اساس `PlayerInformationMessage` اعمال می‌کند.
- **مرگ و احیا (`QSB\DeathSync\`, `QSB\RespawnSync\`)**:
  - تا زمانی که حداقل یک بازیکن زنده است (به جز مرگ‌های کلی `AllowedDeathTypes`: `BigBang`, `Supernova`, `TimeLoop`)، `DeathPatches` توالی مرگ کامل را متوقف کرده، `RespawnOnDeath.ResetPlayer()` بازیکن را تمیز و به موقعیت اسپان Timber Hearth منتقل می‌کند، `PlayerDeathMessage` را همراه با یک جمله تصادفی از `Necronomicon` در چت می‌فرستد و از طریق `MapPatches` (در فاز `RespawnTime`) نقشه رصدخانه متمرکز بر محل مرگ را به عنوان دوربین تماشاگر باز می‌کند.
  - هر هم‌تیمی زنده می‌تواند با کلید تعامل ثانویه روی `QSBPlayerRecoveryPoint` (`ShipRecoveryPoint` به همراه `RespawnHUDMarker`) داخل سفینه (در صورتی که سفینه نابود نشده باشد)، `RespawnManager.RespawnSomePlayer()` را فراخوانی و بازیکن مرده را با `PlayerRespawnMessage` داخل سفینه احیا کند. با مرگ آخرین بازیکن زنده، `EndLoopMessage` حلقه را برای همه می‌بندد.

---

### ۲.۶ سفینه، مدل موشک، ابزارها، برشته‌سازی مارشمالو و آیتم‌ها

- **سفینه (`QSB\ShipSync\`)**:
  - `ShipManager` تنها یک سفینه شبکه مشترک (`ShipTransformSync` + `Vector3VariableSyncer` + `ShipThrusterVariableSyncer`) اسپان می‌کند. هنگام نشستن خلبان در صندلی (`FlyShipMessage`)، مالکیت `NetworkIdentity` سفینه به خلبان منتقل می‌شود و برای بقیه تعامل کابین قفل می‌گردد. سرنشینان با `ShipCustomAttach` (`Hold secondary interact + interact`) می‌توانند هر جای کابین کمربند ببندند.
  - **جلوگیری از لرزش سرنشین (`ShipTransformSync.cs`)**: زمانی که بازیکن محلی داخل سفینه یا در فاصله کمتر از ۱۰۰ متر در بی‌وزنی است، درونیابی غیرفعال شده و اصلاح موقعیت/چرخش سفینه هر `1.0s` یک‌بار با حفظ آفست نسبی بازیکن روی بدنه انجام می‌شود (`ForcePositionAfterTime = 1f`).
  - **سیستم‌های آسیب و اجزای سفینه**: `QSBShipComponent` و `QSBShipHull` خرابی، تعمیر (`RepairTick`) و تمامیت بدنه را همگام می‌کنند؛ `ShipReactorComponent` زمان شمارش معکوس انفجار را روی میزبان رقم می‌زند (`ReactorCountdownMessage`)؛ `QSBShipDetachableModule` و `QSBShipDetachableLeg` از `LinkedWorldObject` برای همگام‌سازی فیزیکی ماژول‌های جداشده (مثل کابین یا پایه‌ها) پس از `Detach()` بهره می‌برند؛ و `HatchController`، `ShipTractorBeamSwitch`، `QSBShipLight` و `LandingCameraMessage` نیز همگام هستند.
- **موشک کنترلی روستا (`QSB\ModelShip\`)**:
  - `ModelShipManager`، `ModelShipTransformSync`، `ModelShipThrusterManager`، `ModelShipThrusterVariableSyncer`، `ModelShipPatches`، `ModelShipThrusterPatches`، `ModelShipThrusterAudioPatches` به همراه پیام‌های `UseFlightConsoleMessage`، `CrashModelShipMessage` و `RespawnModelShipMessage` کل تجربه پرواز و سقوط موشک اسباب‌بازی Timber Hearth را همگام می‌کنند.
- **ابزارهای دستی و کاوشگر (`QSB\Tools\`)**:
  - `PlayerToolsManager` ۴ ابزار را روی دوربین بازیکن راه دور سوار می‌کند:
    1. `FlashlightTool\`: `QSBFlashlight` (پیاده‌ساز `ILightSource` برای اثر واقعی بر اشیای کوانتومی و حسگرهای نور) با `PlayerFlashlightMessage`.
    2. `SignalscopeTool\`: `QSBTool` همراه با `FrequencyPatches` برای همگام‌سازی فرکانس‌ها و سیگنال‌های کشف‌شده (`IdentifyFrequencyMessage`, `IdentifySignalMessage`) و نمایشگر سیگنال‌اسکوپ کابین.
    3. `TranslatorTool\`: `QSBNomaiTranslator` با پرتوافکنی محلی روی `NomaiText`، انیمیشن اسکن و همگام‌سازی وضعیت ترجمه مارپیچ‌های نومانی از طریق `QSB\Tools\TranslatorTool\TranslationSync\SpiralManager.cs` و `SetAsTranslatedMessage`.
    4. `ProbeLauncherTool\` و `ProbeTool\`: برای هر بازیکن هنگام اتصال یک `NetworkProbe` (`PlayerProbeSync` روی `SectoredTransformSync`) اسپان می‌شود؛ پرتاب، لنگر انداختن، بازگردانی، تخریب (`PlayerProbeEventMessage`)، چرخش سه دوربین کاوشگر (`RotateProbeMessage`)، ورود به میدان مخفی‌کننده (`ProbeCloakWatcher`) و اسنپ‌شات گرفتن همگام می‌شوند. لانچرهای ثابت (`QSBStationaryProbeLauncher`) نیز با `ILinkedWorldObject` مالکیت زاویه چرخش را به کاربر فعلی منتقل می‌کنند.
- **برشته‌سازی مارشمالو (`QSB\RoastingSync\`)**:
  - استخوان‌های چوب مارشمالو روی ریگ بازیکن راه دور با ۳ `QSBNetworkTransformChild` حرکت می‌کنند. `EnterExitRoastingMessage` و `RoastingPatches` رویدادهای `Burn`، `Extinguish`، `Remove`، `Replace`، `Shrivel` و `Toss` را روی `QSBMarshmallow` بازپخش کرده و رنگ برشته‌شدن نسبت به `QSBCampfire` به‌صورت محلی شبیه‌سازی می‌شود.
- **آیتم‌های قابل حمل و سوکت‌ها (`QSB\ItemSync\`)**:
  - `ItemManager` پس از ثبت `QSBSlideReelItem` و `QSBWarpCoreItem` (و آیتم‌های DLC در منیجرهایشان)، با بازتاب تمام زیرکلاس‌های دیگر `OWItem` (از جمله آیتم‌های مادهای دیگر) را در `QSBItem<OWItem>` می‌پوشاند و تمام `OWItemSocket`ها و `IItemDropTarget`ها (`QSBOtherDropTarget`) را ثبت می‌کند.
  - `ItemToolPatches` و `ItemRemotePatches` سه وضعیت `ItemState` (`Held` متصل به سوکت دست بازیکن راه دور، `Socketed` داخل سوکت بدون سرقت فانوس روشن توسط دیگری، و `OnGround` با موقعیت و نرمال محلی نسبت به سکتور/ریجیدبادی هدف) را بدون تداخل با ابزار بازیکن محلی منتقل می‌کنند.
  - **ایمنی قطع اتصال (`QSBItem.OnPlayerLeave`)**: هر آیتم پیش از برداشته شدن مکان/سوکت قبلی را ذخیره کرده (`StoreLocation`) و در صورت خروج ناگهانی حامل، به جای خود بازگردانده می‌شود.

---

### ۲.۷ چرخه زمان، ورودی، مجسمه، گزارش سفینه، دیالوگ و تریگرها

- **چرخه زمان و کنترل ورودی (`QSB\TimeSync\`, `QSB\Inputs\`)**:
  - به جای ارسال مداوم مدار سیاره‌ها در شبکه، `WakeUpSync` هر ثانیه اختلاف `Time.timeSinceLevelLoad` کلاینت را با `ServerTimeMessage` میزبان می‌سنجد: در اختلاف `<= 1.0s` مقیاس زمان را به‌نرمی در بازه `0.7f..1.3f` تغییر می‌دهد؛ اگر عقب باشد وارد `State.FastForwarding` (شتاب تا `60x` با `SmoothStep`) و اگر جلو باشد وارد `State.Pausing` (`TimeScale = 0`) می‌شود، هم‌زمان `TimeSyncUI` نمایش داده شده، بازیکن و سفینه نامیرا (`_invincible = true`) می‌شوند و `QSBInputManager` از طریق `InputPatches` (`AbstractCommands.Update`) تمام ورودی‌های گیم‌پلی را تا هم‌ترازی قفل می‌کند. `TimePatches` توقف دستی زمان (`OWTime.Pause`) را مسدود و تغییر زمان حلقه (`SetSecondsRemainingMessage`) را همگام می‌سازد.
- **مجسمه یادبود (`QSB\StatueSync\`)**:
  - `StatueManager` و `StatuePatches` هنگام تحریک `MemoryUplinkTrigger.Update()` پیام `StartStatueMessage` را با مختصات نسبی به Timber Hearth و زاویه دوربین ارسال می‌کنند تا تمام بازیکنان سکانس مجسمه حلقه اول را هم‌زمان تجربه کنند.
- **گزارش سفینه (`QSB\LogSync\`)**:
  - `LogPatches` متد `ShipLogManager.RevealFact` را Postfix کرده، `RevealFactMessage` را هم‌رسانی می‌کند و میزبان کش آن را در `QSBWorldSync.ShipLogFacts` برای تازه‌واردان نگه می‌دارد.
- **دیالوگ‌ها و شرایط ماندگار (`QSB\ConversationSync\`)**:
  - `ConversationManager` پریفب `dialoguebubble.prefab` (از باندل `qsb_conversation`) را با `CameraFacingBillboard` بالای سر NPCها و بازیکنان در حال گفتگو نمایش می‌دهد. `ConversationPatches` تغییرات `DialogueConditionManager`، `PersistentConditionMessage`، ورود/خروج/انتخاب گزینه/صفحه بعدی `CharacterDialogueTree` (با ارسال کلید گره دیالوگ تا هر کلاینت به زبان خودش ببیند) و `RemoteDialogueTrigger` را منتقل می‌کند.
- **تریگرهای حضور (`QSB\TriggerSync\`)**:
  - `TriggerManager` وضعیت حضور بازیکنان (`Occupants`) را روی ۷ حجم کلیدی در `WorldObjects\` همگام می‌کند: `QSBCharacterTrigger`، `QSBSolanumTrigger`، `QSBShrineTrigger`، `QSBVesselCageTrigger`، `QSBInflationTrigger`، `QSBMaskZoneTrigger` و `QSBEyeShuttleTrigger`.

---

### ۲.۸ اجرام کوانتومی، خطرات محیطی و مکانیک‌های تکمیلی دنیا

| زیرپوشه | مسئولیت و نحوه همگام‌سازی |
|---|---|
| `QuantumSync\` | `QuantumManager` با ۸ نوع کوانتومی (`QSBQuantumState`, `QSBSocketedQuantumObject`, `QSBMultiStateQuantumObject`, `QSBQuantumSocket`, `QSBQuantumShuffleObject`, `QSBQuantumMoon`, `QSBEyeProxyQuantumMoon`, `QSBQuantumSkeletonTower`). با ۴ سری پچ در `Visibility\`, بررسی فرستوم دوربین (`ShapeVisibilityTracker`) و انسداد دید (`VisibilityOccluder.CanYouSee`) را روی **همه کلاینت‌ها و تمام کاوشگرها** (`_visibleToProbes`) انجام می‌دهد. `PlayerEntanglementWatcher` نیز تماس بازیکن را با `PlayerEntangledMessage` هم‌رسانی می‌کند. اشیای معمولی به‌صورت پویا به اولین ناظر واگذار می‌شوند اما `QSBQuantumMoon` کاملاً تحت کنترل میزبان (`HostControls => true`) است و `QuantumShrinePatches` تاریکی همه بازیکنان داخل زیارتگاه را بررسی می‌کند. |
| `Anglerfish\` | `AnglerManager` و `QSBAngler` (`LinkedWorldObject` متصل به `AnglerTransformSync`)؛ `AnglerPatches` منطق تعقیب و شنیدن صدا (`OnClosestAudibleNoise`) و بلعیدن (`OnCaughtObject`) را نسبت به نزدیک‌ترین/صوت‌سازترین بازیکن در کل شبکه اجرا می‌کند. |
| `GeyserSync\` | `GeyserManager` و `QSBGeyser`؛ `GeyserPatches` در کلاینت‌ها `GeyserController.Update()` را غیرفعال کرده و میزبان زمان فوران را با `GeyserMessage` دیکته می‌کند. |
| `TornadoSync\` | `TornadoManager` و `QSBTornado`؛ تایمر شکل‌گیری و رویداد `OnEnterCollapseTrigger` روی میزبان تصمیم‌گیری می‌شود (`TornadoFormStateMessage`) و حرکت Perlin محلی باقی می‌ماند. |
| `MeteorSync\` | `MeteorManager` (پس از `LateInitializerManager.isDoneInitializing`)، `QSBMeteorLauncher`، `QSBMeteor` و `QSBFragment` (`FragmentIntegrity` پوسته Brittle Hollow)؛ `ServerMeteorPatches` و `ClientMeteorPatches` پرتاب شهاب‌سنگ‌ها و آسیب پوسته را سمت میزبان متمرکز می‌کنند (`MeteorPreLaunchMessage`, `MeteorLaunchMessage`, `FragmentIntegrityMessage`, `MeteorSpecialImpactMessage`). |
| `JellyfishSync\` | `JellyfishManager` و `QSBJellyfish` با `JellyfishTransformSync` و پیام `JellyfishRisingMessage` برای چرخه بالا/پایین رفتن عروس‌های دریایی Giant's Deep. |
| `OrbSync\` | `OrbManager` و `QSBOrb` (`NomaiInterfaceOrb` + `NomaiOrbTransformSync`)؛ کشیدن گوی با `OwnerQueueAction.Force` مالکیت را می‌گیرد (`OrbDragMessage`, `OrbSlotMessage`) و در قطع اتصال آزاد می‌شود. |
| `ElevatorSync\` | `ElevatorManager` و `QSBElevator` (`ElevatorMessage`) به علاوه `NomaiElevatorPatches` برای جابه‌جایی دستی بازیکن محلی روی محور `BlackHoleForgePivot` و `BlackHoleForge_EntrancePivot` همراه با تنظیم مجدد `CenterOfTheUniverse`. |
| `PoolSync\` | `PoolManager` و `PoolPatches`؛ جایگزینی استریمینگ دوربین حوضچه‌های نومانی با `CustomNomaiRemoteCamera`، `CustomNomaiRemoteCameraPlatform` و `CustomNomaiRemoteCameraStreaming` جهت نمایش صحیح در چندنفره. |
| `CampfireSync\` | `CampfireManager` و `QSBCampfire`؛ همگام‌سازی روشن/خاموش شدن و سوختن اسلاید ریل‌ها (`CampfireStateMessage`, `BurnSlideReelMessage`) بدون همگام‌سازی خوابیدن (که تداخل زمانی ایجاد می‌کرد). |
| `SatelliteSync\` | `SatelliteProjectorManager` و `SatelliteProjectorPatches`؛ همگام‌سازی ورود/خروج پروژکتور ماهواره روستا (`SatelliteProjectorMessage` از نوع `QSBMessage<bool>`) و ارسال تریگر `bool forward` از طریق `SatelliteProjectorSnapshotMessage` (`QSBMessage<bool>`) تا هر کلاینت به جای دریافت بایت‌های تصویر از شبکه، متد `Projector.RenderSnapshot()` را به‌صورت محلی روی `RenderTexture` اختصاصی `512x512` خود (`SatelliteCameraSnapshot`) اجرا کند. |
| `ZeroGCaveSync\` | `ZeroGCaveManager` و `QSBSatelliteNode`؛ همگام‌سازی تیک‌های تعمیر و اتمام تعمیر گره‌های ماهواره در غار بی‌وزنی Timber Hearth (`SatelliteNodeRepairTickMessage`, `SatelliteNodeRepairedMessage`). |

---

### ۲.۹ بسته الحاقی `EchoesOfTheEye` (تمام ۲۰ زیربخش) و پایان بازی `EyeOfTheUniverse` (تمام ۶ زیربخش)

#### الف) تمام ۲۰ زیربخش `QSB\EchoesOfTheEye\` (همگی محافظت‌شده با `DlcOnly => true`)
در ریشه این پوشه کلاس‌های مشترک `QSBRotatingElements.cs` و `RotatingElementsVariableSyncer.cs` قرار دارند که با اتصال حسگرهای نور (`SingleLightSensor`) به صف مالکیت `OwnershipManager` و همگام‌سازی دلتای آرایه `Quaternion`ها (آستانه زاویه > ۱ درجه)، پایه مشترک درها و آسانسورهای چرخان DLC را می‌سازند.

| # | زیرپوشه | اجزا و مکانیسم همگام‌سازی |
|---|---|---|
| ۱ | `AirlockSync\` | `AirlockManager`، `QSBAirlockInterface` (مشتق از `QSBRotatingElements` با `LockedActive => AttachedObject.enabled` برای حفظ مالکیت هنگام حرکت)، `QSBGhostAirlock` و `AirlockVariableSyncer` (همگام‌سازی `_rotatingElements` به همراه `_currentRotation`، `_rotatingSpeed` و `_rotatingDirection`)؛ پچ `AirlockPatches` (`OnCallToOpenFront`/`OnCallToOpenBack`) رویدادهای باز کردن را با `AirlockCallToOpenMessage` و وضعیت اولیه درها و فشار هوا را با `AirlockInitialStateMessage` ارسال می‌کند. |
| ۲ | `AlarmTotemSync\` | `AlarmTotemManager`، `QSBAlarmTotem` و `QSBAlarmBell`؛ استفاده از `OwnershipSync` بر اساس ورود/خروج سکتور، چک نور تمام بازیکنان (`CheckPlayerVisible`) و ارسال `SetVisibleMessage` / `BellHitMessage`. |
| ۳ | `DreamCandles\` | `DreamCandleManager` و `QSBDreamCandle`؛ همگام‌سازی روشن/خاموش شدن شمع‌های دنیای رویا (`SetLitMessage`). |
| ۴ | `DreamLantern\` | `DreamLanternManager`، `QSBDreamLanternController` و `QSBDreamLanternItem`؛ همگام‌سازی `SetLit`، `SetConcealed`، `SetFocus` و `SetRange` (فانوس ارواح فقط سمت میزبان) روی مدل دید و مدل جهانی. |
| ۵ | `DreamObjectProjectors\` | `ProjectorManager` و `QSBDreamObjectProjector`؛ همگام‌سازی فعال‌سازی پل‌ها و اشیای رویا (`ProjectorLitMessage`). |
| ۶ | `DreamRafts\` | `DreamRaftManager`، `QSBDreamRaft` و `QSBSealRaft`؛ همگام‌سازی حرکت و بازنشانی قایق رویا (`RespawnRaftMessage`). |
| ۷ | `DreamWorld\` | پیام‌های `EnterDreamWorldMessage` / `ExitDreamWorldMessage`، ردیابی `AssignedSimulationLantern`، انیماتور ورود به رویا، و `DreamWorldFakePlayer` برای ساخت کالبد خوابیده بازیکن کنار آتش در The Stranger. |
| ۸ | `EclipseCodeControllers\` | `CodeControllerManager`، `QSBEclipseCodeController` و `CodeControllerRemoteUpdater`؛ پچ `CodeControllerPatches` (روی `EclipseCodeController4`) به همراه پیام‌های `InitialStateMessage`، `UseControllerMessage`، `MoveSelectorMessage` و `RotateDialMessage` قفل تعامل کاربر فعلی (با آزادسازی در `OnPlayerLeave`)، حرکت نشانگر، چرخش حلقه‌های کد و وضعیت اولیه آن‌ها را همگام می‌کند. |
| ۹ | `EclipseDoors\` | `DoorManager`، `QSBEclipseDoorController` (مشتق از `QSBRotatingElements` با پریفب شبکه `DoorPrefab`) و `EclipseDoorVariableSyncer`؛ با اشتراک رویدادهای `OnDetectLocalLight`/`OnDetectLocalDarkness` از `QSBLightSensor`های متصل (`_lightSensors`)، مالکیت را از `OwnershipManager` گرفته و دلتای چرخش `_rotatingElements` درهای خورشیدگرفتگی The Stranger را همگام می‌کند. |
| ۱۰ | `EclipseElevators\` | `EclipseElevatorManager`، `QSBEclipseElevatorController` (مشتق از `QSBRotatingElements` با `ElevatorPrefab` و `EclipseElevatorVariableSyncer` برای همگام‌سازی دنده‌های چرخان `_rotatingElements`) و `QSBElevatorDestination`؛ پچ `EclipseElevatorPatches` متد `ElevatorDestination.OnPressInteract` را Postfix کرده و پیام `CallElevatorMessage` را برای چرخاندن چرخ‌دنده رابط (یا پخش خطا) و اجرای `OnElevatorCalled` در همه کلاینت‌ها ارسال می‌کند. |
| ۱۱ | `Ghosts\` | بزرگ‌ترین زیرسیستم DLC (**۶۰ فایل** `.cs`): `GhostManager` (`QSBGhostController`, `QSBGhostEffects`, `QSBPrisonerEffects`, `QSBGhostSensors`, `QSBGhostNodeMap`, `QSBGhostGrabController`)، برطرف‌سازی باگ محدوده سکتور `City`، و شبیه‌سازی Utility AI سمت میزبان در `QSBGhostBrain` با **۱۴ اکشن همگام‌شده** (`QSBChaseAction`, `QSBElevatorWalkAction`, `QSBGrabAction`, `QSBGuardAction`, `QSBHuntAction`, `QSBIdentifyIntruderAction`, `QSBPartyHouseAction`, `QSBPartyPathAction`, `QSBSearchAction`, `QSBSentryAction`, `QSBSleepAction`, `QSBSleepwalkAction`, `QSBStalkAction`, `QSBWaitAction`)، داده‌های حسگر برای هر بازیکن (`QSBGhostSensorData`)، ۲۱ پیام وضعیت/حرکت/گرفتن بازیکن و پچ‌های ۴ کارگردان (`GhostHotelDirector`, `GhostPartyDirector`, `GhostPartyPathDirector`, `GhostZone2Director`). |
| ۱۲ | `GrappleTotemSync\` | `GrappleTotemManager`، `QSBGrappleTotem` (`WorldObject<LanternZoomPoint>`) و پچ `GrappleTotemPatches`؛ پچ Prefix روی `OnDetectLight` تضمین می‌کند تنها فانوس بازیکن محلی توتم قلاب را فعال سازد و Postfix روی `StartZoomIn` پیام `GrappleAnimateMessage` را برای فعال‌سازی تریگر `"Zoom"` روی `_totemAnimator` سایر کلاینت‌ها ارسال می‌کند. |
| ۱۳ | `LightSensorSync\` | `LightSensorManager`، `QSBLightSensor` و `QSBPlayerLightSensor`؛ پچ `LightSensorPatches` (`OnSectorOccupantsUpdated`، `ManagedFixedUpdate` و `UpdateIllumination` روی `SingleLightSensor` برای لحاظ کردن نور چراغ‌قوه، کاوشگر و فانوس بازیکنان راه دور) به همراه پیام‌های `SetIlluminatedMessage`، `IlluminatingLanternsMessage`، `PlayerSetIlluminatedMessage` و `PlayerIlluminatingLanternsMessage` وضعیت تمام حسگرهای نوری محیطی و حسگرهای نور بازیکن (جدا از `CameraDetector`های بازیکن) را همگام می‌کند. |
| ۱۴ | `PictureFrameDoors\` | `PictureFrameDoorsManager`، رابط `IQSBPictureFrameDoor` و دو پیاده‌سازی `QSBPictureFrameDoorInterface` و `QSBGlitchedCodeDoorInterface` (مشتق از `QSBPictureFrameDoor<T>`)؛ پچ `PictureFrameDoorInterfacePatches` (`ToggleOpenState`) پیام `PictureFrameDoorMessage` را برای باز/بسته کردن درهای مخفی تابلو و کدهای گلیچ‌شده، به‌روزرسانی پرامپت و پخش صدای گلیچ (به علاوه `SendInitialState` برای تازه‌واردان) می‌فرستد. |
| ۱۵ | `Prisoner\` | `PrisonerManager`، `PrisonerBehaviourCueMarker` (۶ نشانه رفتاری)، `QSBPrisonerMarker`، `QSBPrisonerBrain` و `QSBPrisonCellElevator` (با بافت‌های سفارشی `QSB\Assets\cellevator*.png`). |
| ۱۶ | `RaftSync\` | `RaftManager`، `QSBRaft` (`RaftTransformSync` + مالکیت اجباری هنگام هل دادن)، `QSBRaftDock` و `QSBDamRaftLift` (`RaftCarrierOnEntryMessage`, `RaftDockOnPressInteractMessage`). |
| ۱۷ | `Sarcophagus\` | `SarcophagusManager` و `QSBSarcophagus` (`OpenMessage` برای باز کردن تابوت زندانی). |
| ۱۸ | `SlideProjectors\` | `SlideProjectorManager` و `QSBSlideProjector` (قفل تعامل کاربر فعلی، آزادسازی خودکار در `OnPlayerLeave` روی میزبان، همگام‌سازی موسیقی ریل و `SendInitialState`)؛ پچ `SlideProjectorPatches` رویدادهای `OnPressInteract`/`CancelInteraction` و `NextSlide`/`PreviousSlide` را با پیام‌های `UseSlideProjectorMessage`، `NextSlideMessage` و `PreviousSlideMessage` همگام می‌کند. |
| ۱۹ | `VisionTorch\` | `VisionTorchManager` و `QSBVisionTorchItem` (`VisionTorchProjectMessage`). |
| ۲۰ | `WineCellar\` | `WineCellarManager`، `QSBWineCellarSwitch` و پچ `WineCellarPatches` (`WineCellarSwitch.OnPressInteract`)؛ فعال‌سازی کلید مخفی زیرزمین شراب پیام `WineCellarSwitchMessage` را برای بازپخش `OnPressInteract()` در کلاینت‌ها می‌فرستد و در `SendInitialState` برای تازه‌واردها تکرار می‌شود. |

#### ب) تمام ۶ زیربخش `QSB\EyeOfTheUniverse\`
| # | زیرپوشه | نقش در سکانس پایانی بازی |
|---|---|---|
| ۱ | `EyeStateSync\` | پیام‌های `EyeStateMessage` و `FlickerMessage`؛ پیگیری فاز هر بازیکن (`AboardVessel`, `WarpedToSurface`, `Observatory`, `ForestOfGalaxies`, `ForestIsDark`, `InstrumentHunt`, `JamSession`). |
| ۲ | `GalaxyMap\` | `GalaxyMapManager`، `CustomDialogueTree`، `QSBDialogueNode`، `GalaxyMapPatches` و `ZoomOutMessage`؛ قبل از ورود تمام بازیکنان به `Observatory` اخطار دیالوگی نمایش داده و تعامل نقشه کهکشان را مسدود می‌کند تا همه با هم زوم‌اوت کنند. |
| ۳ | `ForestOfGalaxies\` | `ForestPatches`، `EyeCloneSeenMessage`، `KillGalaxiesMessage`؛ نور چراغ‌قوه و کاوشگر همه بازیکنان را در `OldGrowthForestController.CheckIllumination` لحاظ کرده و تله‌پورت کلون‌ها و خاموشی کهکشان‌ها را هماهنگ می‌کند. |
| ۴ | `InstrumentSync\` | `QuantumInstrumentManager`، `QSBQuantumInstrument`، `QuantumInstrumentPatches` و `GatherInstrumentMessage` برای جمع‌آوری سازهای مسافران. |
| ۵ | `MaskSync\` | `MaskManager` و `MaskPatches`؛ هماهنگ‌سازی پرواز شاتل Solanum (`WentOnSolanumsWildRide`, `FlickerOutShuttle`) و تله‌پورت دسته جمعی سرنشینان در `MaskZoneController.OnFinishGather`. |
| ۶ | `Tomb\` | (`DlcOnly => true`) `TombManager`، `EyeTombWatcher`، `EyeTombControllerPatches`، `EyeMirrorControllerPatches` و ۵ پیام (`CloseDoorMessage`, `EnterExitStageMessage`, `ShowStageMessage`, `ToggleLitStateMessage`, `UseTombMessage`) برای همگام‌سازی حضور Prisoner در پایان بازی. |

---

### ۲.۱۰ صدا، رابط کاربری، بومی‌سازی، دیباگ، API عمومی و محدودیت‌های تأییدشده QSB

- **صدا (`QSB\Audio\`)**:
  - `QSBPlayerAudioController` (منابع صوتی `_oneShotExternalSource`, `_repairToolSource`, `_damageAudioSource`)، `PlayerAudioControllerPatches`، `PlayerMovementAudioPatches`، `PlayerImpactAudioPatches`، `ThrusterAudioPatches`، `QSBThrusterAudio`، `QSBJetpackThrusterAudio` و `QSBAudioSourceOneShotTracker` صدای قدم‌ها، پرش، تعامل ابزارها، تعمیر، پاشش و رانش جت‌پک/سفینه را منتقل می‌کنند.
  - **نکته کلیدی**: پس از جستجوی کامل در سورس QSB، **هیچ زیرسیستم چت صوتی (Voice Chat / Proximity Mic / Opus)** در QSB وجود ندارد؛ ارتباط صوتی بازیکنان از طریق ابزارهای جانبی مثل Discord یا مادهای TTS متصل به رویداد چت متنی انجام می‌شود.
- **رابط کاربری، چت و بومی‌سازی (`QSB\HUD\`, `QSB\Localization\`, `QSB\Translations\`, `QSB\AssetBundles\`)**:
  - `MultiplayerHUDManager` باندل `qsb_hud` را لود کرده، لیست `PlayerBox`ها (همراه با آیکون سیاره داینامیک از `ShipLogMapMode` و `PlanetTrigger` در صورت اجازه `ServerSettingsManager`) و چت متنی ۱۰ خطی (`Enter` یا `/` با کلاه فضانوردی و تاریخچه دکمه بالا) را رندر می‌کند. `PlayerHUDMarker`، `PlayerMapMarker` و `MinimapPatches` موقعیت بازیکنان را در HUD و نقشه سیاره‌ای (با فیلتر پنهان‌سازی در DreamWorld/Bramble/QuantumMoon) نمایش می‌دهند.
  - `QSBLocalization` و `Translation` ۹ فایل زبان در `Translations\` (`de.json`, `en.json`, `fr.json`, `kr.json`, `pt-br.json`, `ru.json`, `spanish.json`, `tr.json`, `zh_CN.json`) را با رویداد تغییر زبان بازی همگام می‌کنند. تمام پریفب‌های شبکه، پوسته‌ها، حباب گفتگو و HUD در ۶ باندل `AssetBundles\` (`qsb_conversation`, `qsb_empty`, `qsb_hud`, `qsb_network`, `qsb_network_big`, `qsb_skins`) قرار دارند.
- **ابزارهای دیباگ و کاربردی (`QSB\Utility\`)**:
  - شامل `CommandInterpreter` (دستورات `/ship repair`, `/ship damage headlight`, `/ship open-hatch`, `/copy-id` در حالت Debug)، `DebugActions` (کلیدهای میانبر Numpad برای تله‌پورت به بازیکنان، DreamWorld، Vessel، اجرای ابرنواختر و اسپان بازیکن جعلی)، `DebugGUI` (پنل ۴ ستونه تله‌متری زنده)، `Popcron.Gizmos` (رسم برچسب و خط سه‌بعدی اشیا)، `Delay`، `ListStack` و `DebugLog`.
- **API عمومی مادینگ (`QSB\API\`, `APITestMod\`)**:
  - `QSBCore.GetApi()` اینترفیس `IQSBAPI` را بازمی‌گرداند که شامل ثبت ماد اجباری (`RegisterRequiredForAllPlayers`)، پرس‌وجوی میزبان/بازیکنان/بدنه/دوربین، ذخیره و همگام‌سازی داده سفارشی هر بازیکن با `BinaryFormatter` (`SetCustomData<T>` / `GetCustomData<T>` از طریق `AddonCustomDataSyncMessage`)، ارسال پیام دلخواه (`SendMessage<T>` / `RegisterHandler<T>` از طریق `AddonDataManager` با توصیه < ۱۱۰۰ بایت) و رویدادهای `OnPlayerJoin`، `OnPlayerLeave` و `OnChatMessage` است (متد ثبت ماد تزئینی `RegisterNotRequiredForAllPlayers` به‌صورت متد `public static` مستقیماً روی `QSBCore` در `QSB\QSBCore.cs` تعریف شده است).
- **محدودیت‌ها و نقص‌های تأییدشده در کد QSB**:
  1. **نبود چت صوتی** (تنها SFX و چت متنی).
  2. **محلی بودن `PlayerResources`**: اکسیژن، سوخت و سلامت بازیکنان بین کلاینت‌ها همگام نیست.
  3. **نبود همگام‌سازی `ShipEjectionSystem`**: مکانیسم پرتاب صندلی خلبان (Eject) هیچ پچ یا پیامی در QSB ندارد (فقط خود ماژول پس از جدا شدن در `QSBShipDetachableModule` رهگیری می‌شود).
  4. **باگ شناخته‌شده Autopilot در رانشگر سفینه**: در `ShipThrusterVariableSyncer.cs:24` صراحتاً کامنت `// bug : this doesn't account for autopilot` وجود دارد.
  5. **باگ `ItemState.HasBeenInteractedWith`**: در `ItemState.cs:10` ذکر شده که برخی مسیرهای برداشتن آیتم از راه دور پرچم `HasBeenInteractedWith` را تنظیم نمی‌کنند و ممکن است در همگام‌سازی اولیه برای تازه‌واردها جا بیفتند.
  6. **قفل نرم‌افزاری به Steamworks / Mirror IL Weaving**: وابستگی به `MirrorWeaver`، `QSBPatcher` و ترفند `AppID 480` + `SteamRerouter`، و نیاز میزبان به داشتن سخت‌افزار اجرای کامل بازی.

---

## ۳. ممیزی کامل `OWDirectMP` و تحلیل تطبیقی با QSB

### ۳.۱ ساختار فعلی مخزن و پروژه‌های `OWDirectMP`
راه‌حل `OWDirectMP.sln` شامل ۳ پروژه اصلی است و ۲ پروژه مکمل (`OWDirectMP.TestBot` و `tests/TestProtocolV3`) به همراه خروجی آماده لینوکس (`publish-ubuntu/`) و اسکریپت‌های استقرار (`setup_ubuntu.sh`، `update_server.sh`) در مخزن قرار دارند:

| پروژه / مسیر | چارچوب هدف | نقش و اجزای اصلی |
|---|---|---|
| `OWDirectMP.Shared` | `netstandard2.0` (`LangVersion 9.0`, `Nullable=enable`) | `ProtocolConstants.cs` (نسخه مود `1.3.0`، `ProtocolVersion = 3`، پورت `7777`، `TickRateHz = 50`، `MaxPacketSize = 262144`، `LoopDurationSeconds = 1320f`؛ نکته: `README.md:20` هنوز به اشتباه `20 Hz` نوشته است)، `PacketType.cs` (`1..20`)، `PacketModels.cs` (`NetVec3`, `NetQuat`, `PlayerStateFlags`, `WorldObjectKind` `1..27`, `PlayerActionType`, DTOها)، `PacketSerializer.cs` (`FramedPacket`, `Frame`, `ReadFrameAsync`, `ReadFrameSync`). |
| `OWDirectMP.Server` | `net8.0` (Exe) | `Program.cs` (آرگومان `--port`/`OWMP_PORT`، سیگنال‌های POSIX `SIGTERM`/`SIGINT`، دستورات کنسولی `help`/`list`/`say`/`kick`/`loop`/`resetloop`/`quit`)، `GameServer.cs` (۷۲۷ خط: `TcpListener`، `ServerTickLoopAsync` ۱ ثانیه‌ای، `ClientTimeoutMs = 12000`، کلاک حلقه، ریست خودکار وقتی همه مرده‌اند با کول‌داون `2.5s`، کش Snapshot)، `ClientSession.cs` (۱۰۴ خط: `TcpClient` با `NoDelay = true`، صف `Channel.CreateBounded<byte[]>(256, DropOldest)`). |
| `OWDirectMP.Mod` | `net48` (OWML `2.9.0`, `manifest.json`) | `OWDirectMPMod.cs` (**۲,۰۷۷ خط**)، `SharedWorldManager.cs` (**۴,۷۶۷ خط**)، `RemotePlayerProxy.cs` (**۱,۵۸۹ خط**)، `MPMenuUI.cs` (**۷۵۱ خط**)، `ModelTemplateCache.cs` (**۴۶۵ خط**)، `NetClient.cs` (**۴۰۲ خط**)، `ModDebugBridge.cs` (**۲۴۰ خط**)، `AstroSyncHelper.cs` (**۱۷۳ خط**)، و `default-config.json` (۸ تنظیم کاربر). |
| `OWDirectMP.TestBot` | `net8.0` | بات تست و هم‌سفر بدون سر ۵۰ هرتزی (`Program.cs`, `BotWorldState.cs`, `BotBrain.cs` ۱,۲۹۴ خط، `AgentBridgeServer.cs` ۱۷۹ خط) با رابط HTTP روی `127.0.0.1:7788` (`/health`, `/state`, `/events`, `/act`, `/shutdown`)، حالت‌های `Follow`/`Patrol`/`Orbit`/`Stay`/`Explore`/`GoTo`، واکنش خودکار `SpawnFriend` و پیوستن به سفینه/قایق. |
| `tests\TestProtocolV3` | `net8.0` | تست یکپارچه‌سازی `Program.cs` (۴۵۴ خط): اجرای خودکار `OWDirectMP.Server.exe` روی پورت `7894` و آزمایش واقعی اتصال چند کلاینت، `WorldStateSnapshot`، `ItemSocketSync`، `RaftSync`، `PassengerSync`، انواع `WorldObjectState`، `LanternFocused`، ورود کلاینت سوم (Late-Joiner)، `GhostSync`، `SpawnFriend`، ریست خودکار مرگ همگانی و ریست سرور خالی. |
| `publish-ubuntu\` | `linux-x64` self-contained | دایرکتوری انتشار چندفایلی (`multi-file self-contained`) شامل فایل اجرایی میزبان `OWDirectMP.Server`، اسمبلی‌های `OWDirectMP.Server.dll` و `OWDirectMP.Shared.dll`، و کتابخانه‌های اجرایی `.NET 8` (`.dll`/`.so`) آماده اجرا روی اوبونتو با `tmux` یا `systemd`. |

### ۳.۲ جزئیات پروتکل v3 و چرخه اجرا
- **فریم‌گذاری (`PacketSerializer.cs:430-489`)**: `[4-byte Int32 Little-Endian bodyLength][1-byte PacketType][payload]` روی یک جریان TCP.
- **۲۰ نوع پکت (`PacketType` `1..20`)**:
  `JoinRequest(1)`, `JoinResponse(2)`, `PlayerJoined(3)`, `PlayerLeft(4)`, `PlayerState(5)`, `ShipState(6)`, `TimeLoopSync(7)`, `ChatMessage(8)`, `Ping(9)`, `Pong(10)`, `Disconnect(11)`, `ShipLogFactRevealed(12)`, `WorldObjectState(13)`, `WorldStateSnapshot(14)`, `ProbeState(15)`, `PlayerAction(16)`, `RaftSync(17)`, `ItemSocketSync(18)`, `PassengerSync(19)`, `GhostSync(20)`.
- **۲۷ نوع شیء دنیا (`WorldObjectKind` `1..27`)**:
  `Door(1)`, `NomaiSlot(2)`, `Campfire(3)`, `Elevator(4)`, `DreamCandle(5)`, `GhostDoor(6)`, `RaftCarrier(7)`, `DreamObjectProjector(8)`, `DreamProjection(9)`, `RaftDock(10)`, `ShipHatch(11)`, `ShipTractorBeam(12)`, `GhostElevator(13)`, `PrisonCellElevator(14)`, `WineCellarSwitch(15)`, `TorchProjector(16)`, `NomaiMultiPartDoor(17)`, `SlideProjector(18)`, `LinearElevator(19)`, `NomaiElevator(20)`, `DreamTorch(21)`, `OldDreamCandle(22)`, `HauntedCandle(23)`, `NomaiGateway(24)`, `Sarcophagus(25)`, `EclipseCode(26)`, `RotaryDial(27)`.

### ۳.۳ نقاط قوت معماری `OWDirectMP` (سرمایه‌هایی که باید حفظ شوند)
1. **سرور اختصاصی مستقل `.NET 8` بدون قفل Steam/EOS**: امکان بازی بدون محدودیت فروشگاه، بدون نیاز به Spacewar `AppID 480` و امکان میزبانی دائمی روی سرور لینوکس (`publish-ubuntu/`).
2. **سیستم مختصات مبدأ شناور (`AstroSyncHelper.cs`)**: نگاشت مختصات در فضای محلی ۱۹ جرم `AstroObject.Name` به همراه کسر سرعت نقطه‌ای `astroRb.GetPointVelocity(bodyPos)` و پشتیبانی صریح از همسایگی `RingWorld` و `DreamWorld` بدون نیاز به AssetBundle یا `FakeSector` پیچیده.
3. **بازسازی بصری خالص (`ModelTemplateCache.cs`)**: استخراج خالص `MeshFilter` / `MeshRenderer` / `SkinnedMeshRenderer` / `Animator` بدون کلون کردن اسکریپت‌های مخرب مثل `Camera`، `Canvas`، `SingularityController`، `ProxyShadowCaster` یا `StreamingController` که مانع باگ صفحه سفید و تداخل `ImpactSensor` می‌شود.
4. **مدل سفینه اشتراکی واحد + `[B]`/`[Space]` Buckle**: به جای اسپان چند سفینه و آشوب فیزیکی، همه بازیکنان از `Locator.GetShipBody()` مشترک استفاده می‌کنند و سرنشینان با `OWDirectMP_PassengerBuckle` درون کابین ایمن می‌مانند.
5. **پوشش عملی DreamWorld و DLC**: همگام‌سازی `RaftController` / `DreamRaftController` (با سرکوب برخورد ناعادلانه سرنشینان)، `GhostBrain` (`GhostSyncPacket`)، و پچ خلاقانه `SingleLightSensorUpdateIlluminationPatch` برای روشن کردن حسگرهای نور با فانوس بازیکنان راه دور.
6. **تماشاگر و احیا**: `OWDirectMP_SpectatorCam` (حالت اول/سوم شخص با تعویض هدف) و `PlayerActionType.SpawnFriend` از داخل کابین سفینه، به علاوه کمک مجاورتی `[G]` (`ShareAid`).
7. **زیرساخت مدرن تست و اتوماسیون**: وجود `ModDebugBridge` (`/health`, `/scene`, `/resume`, `/spectate`, `/warp`, `/screenshot`)، `OWDirectMP.TestBot` و `tests/TestProtocolV3` یک مزیت مهندسی بزرگ نسبت به QSB است که نباید از دست برود.

### ۳.۴ گلوگاه‌ها، نقص‌ها و بدهی‌های فنی تأییدشده `OWDirectMP`
1. **انباشتگی تک‌فایلی و بدهی نگهداری**:
   - `SharedWorldManager.cs` (**۴,۷۶۷ خط**) و `OWDirectMPMod.cs` (**۲,۰۷۷ خط**) و `RemotePlayerProxy.cs` (**۱,۵۸۹ خط**) تمام منطق را در کلاس‌های غول‌پیکر بدون جداسازی مسئولیت انباشته‌اند.
   - وجود **۲۲۰ فیلد استاتیک خام Reflection** (`private static readonly FieldInfo/MethodInfo/PropertyInfo` شامل **۲۱۳** مورد در `SharedWorldManager.cs` و **۷** مورد در `RemotePlayerProxy.cs`) و **۲۶۱ فراخوانی بازتاب** در `OWDirectMP.Mod` (**۲۴۶** فراخوانی `AccessTools.Field/Method/Property` + **۱۵** فراخوانی `.GetField/.GetMethod/.GetProperty`) به همراه بلوک‌های فراوان `catch { }` خاموش در کلاینت و سرور که عیب‌یابی ناهماهنگی‌ها را دشوار می‌کند.
   - فعال بودن دائمی پچ‌های Harmony پس از `Start()` بدون تفکیک فازی (در مقایسه با `QSBPatchManager`).
2. **گلوگاه‌های شبکه و سریال‌سازی**:
   - تخصیص `new MemoryStream(64)` + `.ToArray()` در هر `PacketSerializer.Frame()` و `new MemoryStream(payload)` در هر `Read<T>()`؛ در نرخ ۵۰ هرتز، این یعنی صدها تخصیص GC در ثانیه به ازای هر بازیکن.
   - نبود **Dirty-Checking** در `SendLocalStates()` (ارسال بدون توقف ۵۰ هرتز حتی در سکون مطلق).
   - **Head-of-Line Blocking** روی تک‌جریان TCP: گم‌شدن یک بسته `PlayerState` باعث تاخیر در رسیدن بسته‌های حیاتی مثل `WorldObjectState`، `SpawnFriend` یا `ChatMessage` می‌شود.
   - نبود اعتبارسنجی نسخه ماد/بازی/DLC و لیست مادهای نصب‌شده در `JoinRequestPacket` (`GameServer.cs:228` فقط `ProtocolVersion == 3` را چک می‌کند).
3. **آسیب‌پذیری در آدرس‌دهی اشیا**:
   - `GetTransformPath` از مسیر سلسله‌مراتبی به همراه اندیس فرزند (`[0]`, `[1]`) استفاده می‌کند؛ در صورت تفاوت جزئی سلسله‌مراتب بین نسخه‌های بازی (Steam/Epic/Gamepass) یا پس از `OWRigidbody.Awake()` (`unparent`) یا حضور مادهای دیگر، مسیرها شکسته می‌شوند و هیچ بررسی یکپارچگی MD5 هنگام اتصال وجود ندارد.
4. **خلأهای همگام‌سازی و گیم‌پلی**:
   - **نبود `CameraPitch` و `AngularVelocity`** در `PlayerStatePacket` و `ShipStatePacket` (به همین دلیل `SingleLightSensor` مجبور به استفاده از مخروط ۶۵ درجه شده و سر بازیکن راه دور بالا/پایین را نگاه نمی‌کند).
   - **حمل و رهاسازی آزاد آیتم‌ها**: فقط قرار دادن/برداشتن در `OWItemSocket` همگام است؛ آیتم در دست بازیکن (`ItemCarryTool`)، رها کردن روی زمین و بازگرداندن آیتم در قطع اتصال وجود ندارد.
   - **سفینه و کاوشگر**: خرابی بدنه/قطعات/رآکتور/ماژول‌های جداشونده/چراغ/دوربین فرود سفینه و مدل واقعی/دوربین/اسنپ‌شات `SurveyorProbe` همگام نیستند (پروکسی کاوشگر فعلاً صرفاً کره و استوانه ساده است).
   - **مکانیک‌های بزرگ غایب**: کل سیستم **کوانتومی** (`QuantumMoon`, قطعات و درهم‌تنیدگی)، **خطرات محیطی** (`Anglerfish`, `Geyser`, `Tornado`, `Meteor`/`FragmentIntegrity`, `Jellyfish`)، **توالی `EyeOfTheUniverse`**، `Signalscope`، `Translator`، `Roasting`، همگام‌سازی پیوسته فیزیک/کشیدن `NomaiOrb` در حین حرکت (`OrbDragMessage`/`NomaiOrbTransformSync` در QSB — لازم به ذکر است `OWDirectMP` هم‌اکنون `_orbs` را کش کرده و فعال/غیرفعال شدن گسسته اسلات‌ها را با `WorldObjectKind.NomaiSlot` از طریق `HandleSlotActivated`/`HandleSlotDeactivated` همگام می‌کند)، `NomaiRemoteCameraPlatform`، `Statue`، دیالوگ‌ها و شرایط ماندگار (`dictConditions`).
   - **چرخه نشست و ذخیره**: نبود **سد آماده‌باش (`ReadyBarrier`)** و تنظیم نرخ زمان (`OWTime.SetTimeScale`) در شروع حلقه؛ و **نوشتن مستقیم `ShipLog` در پروفایل تک‌نفره** بدون فایل ذخیره مجزای چندنفره.

### ۳.۵ ماتریس مقایسه معماری QSB در برابر `OWDirectMP`

| بُعد معماری | `QSB` (`1.5.1`) | `OWDirectMP` (`1.3.0`) | راهبرد بهینه برای `OWDirectMP` |
|---|---|---|---|
| توپولوژی و سرور | Listen-Server (Host با Unity+OW کامل) | Dedicated Server (`.NET 8` بدون Unity) | **حفظ Dedicated `.NET 8`** + واگذاری منطق فیزیکی به کلاینت مرجع منتخب |
| لایه انتقال | `SteamTransport` (`480`) + `kcp2k` UDP | یک سوکت TCP (`NoDelay=true`) | **حفظ TCP مستقیم** + بهینه‌سازی بافر (`ArrayPool`) + کانال UDP اختیاری در فاز ۵ |
| آدرس‌دهی اشیا | `PreUnparent` + `DeterministicPath` + هش MD5 | `TransformPath` با `[SiblingIndex]` | **پذیرش کامل الگوی QSB** (`PreUnparent` + MD5 Verification) |
| ساختار کد کلاینت | ۴۹ پوشه ماژولار + `IAddComponentOnStart` | ۲ فایل غول‌پیکر (`SharedWorldManager` + `OWDirectMPMod`) | **بازمعماری به ماژول‌های مستقل** با رجیستری داخلی سبک |
| پچ‌های Harmony | `QSBPatchManager` ۵ فازی + `QSBPatch.Remote` | همه‌چیز پچ‌شده از `Start()` | **تبدیل به پچ‌های فازی** (ایمن‌سازی تک‌نفره در زمان قطع اتصال) |
| همگام‌سازی زمان | `ServerTimeMessage` + `WakeUpSync` (`OWTime.SetTimeScale`) | تایمر سرور + `SetSecondsRemaining` مستقیم | **افزودن `ReadyBarrier` + `WakeUpSync`** در `1.0s` |
| سفینه | ۱ سفینه مشترک + آسیب/ماژول/چراغ/کمربند | ۱ سفینه مشترک + `[B]` Buckle (بسیار پایدار) | **حفظ مدل فعلی** + افزودن آسیب، چراغ، دوربین فرود و ماژول‌ها |
| فایل ذخیره | ایزوله (`data_mult.owsave`) + ارسال در ورود | تغییر مستقیم فایل ذخیره تک‌نفره بازیکن | **پیاده‌سازی فوری پروفایل ذخیره ایزوله MP** |
| تست و دیباگ | `DebugGUI` + `DebugActions` + `SteamTransportTest` | `ModDebugBridge` + `TestBot` + `TestProtocolV3` | **حفظ و گسترش `TestBot` و `TestProtocolV3`** برای هر فاز |

---

## ۴. الگوی تطبیق معماری Listen-Server به Dedicated Server (`.NET 8`)

چالش بنیادین در الهام‌گیری از QSB این است که در QSB، سرور همان کلاینت میزبان است که صحنه کامل Outer Wilds، `NetworkServer` و `NetworkIdentity` را در حافظه دارد؛ در حالی که `OWDirectMP.Server` یک سرویس خالص `.NET 8` است که روی Ubuntu بدون گرافیک و بدون `Assembly-CSharp` اجرا می‌شود. برای پر کردن این شکاف، مسئولیت هر زیرسیستم باید در یکی از سه لایه زیر دسته‌بندی شود:

```
┌────────────────────────────────────────────────────────────────────────────┐
│              ماتریس ۳ لایه توزیع شبیه‌سازی در OWDirectMP جدید             │
├──────────────────────────┬──────────────────────────┬──────────────────────┤
│  ۱. سرور خالص (.NET 8)   │ ۲. کلاینت مرجع (Elected)  │ ۳. کلاینت محلی       │
│  Pure Server Authority   │  Relay-Client Simulated  │   Client-Owned       │
├──────────────────────────┼──────────────────────────┼──────────────────────┤
│ • شناسه و احراز نسخه/DLC │ • هوش مصنوعی `GhostBrain` │ • کنترل بازیکن محلی  │
│ • ساعت حلقه و LoopCount  │ • هوش مصنوعی `Anglerfish`│ • کاوشگر شخصی       │
│ • سد آماده‌باش (Barrier) │ • فوران `Geyser`/`Tornado`│ • `PlayerResources`  │
│ • ثبت و چک هش MD5 اشیا   │ • شهاب‌سنگ و پوسته BH    │ • انیمیشن و VFX محلی  │
│ • صف مالکیت (LeaseQueue) │ • وضعیت `QuantumMoon`    │ • رندر حباب دیالوگ  │
│ • مخزن ShipLog و Save    │ • رآکتور و آسیب سفینه   │ • ترجمه بومی متون   │
└──────────────────────────┴──────────────────────────┴──────────────────────┘
```

### مکانیسم کلیدی: سرویس اجاره مالکیت و انتخاب مرجع (`AuthorityLeaseManager`)
در نبود یک Host دارای Unity در سرور، `OWDirectMP.Server` نقش **داور قطعی مالکیت (Authority Arbitrator)** را ایفا می‌کند:
1. **انتخاب مرجع صحنه (`SceneAuthority`)**: سرور برای هر صحنه (`SolarSystem` و `EyeOfTheUniverse`) کمترین `PlayerId` آماده و متصل در آن صحنه (و در حالت DLC برای صحنه‌های Simulation، اولین بازیکن حاضر) را به‌عنوان **کلاینت شبیه‌ساز مرجع (`WorldAuthorityClientId`)** معرفی می‌کند. اگر این کلاینت خارج شود یا تایم‌اوت بخورد، سرور بلافاصله در کمتر از یک فریم کلاینت بعدی را ارتقا داده و `AuthorityChangedPacket` صادر می‌کند. برای جلوگیری از ریست ناگهانی تایمرها یا پرش حالت در حین انتقال مرجع (حتی وقتی مرجع جدید در سکتور متفاوتی بوده است)، `OWDirectMP.Server` باید چک‌پوینت‌های فشرده شبیه‌سازی (نظیر تایمر انفجار رآکتور، اندیس مدار فعلی `QuantumMoon`، بیت‌مپ سلامت قطعات `FragmentIntegrity` و فاز گیزِرها) را در `PersistentStateStore` کش کرده و هم‌زمان با `AuthorityChangedPacket` بازپخش کند.
2. **اجاره مالکیت شیء (`ObjectLease`)**: برای اشیای تعاملی مثل سفینه (`FlyShip`)، گوی‌های نومانی (`NomaiOrb`)، لانچر ثابت، قایق‌ها (`Raft`) و درهای نوری چرخان (`QSBRotatingElements`)، سرور یک صف مالکیت با قابلیت `RequestLease(objectId, force)` و `ReleaseLease(objectId)` نگه می‌دارد و در `RemoveSessionAsync` تمام اجاره‌های بازیکن خارج‌شده را بلافاصله به نفر بعدی صف یا سرور بازمی‌گرداند (معادل دقیق `OwnershipManager.cs` در QSB بدون وابستگی به `Mirror.NetworkIdentity`).
3. **اعتبارسنجی با قابلیت Replay**: سرور برای هر تغییر وضعیت ماندگار (اسلات آیتم، ShipLog، شرایط دیالوگ، وضعیت درها و اشیا) و چک‌پوینت‌های فشرده شبیه‌سازی، آخرین وضعیت تاییدشده را نگه می‌دارد تا هم تازه‌واردان و هم مرجع جدید پس از Failover، `WorldStateSnapshot` و وضعیت شبیه‌سازی را مستقیم از سرور `.NET 8` بگیرند.

---

## ۵. نقشه بازمعماری ماژولار `OWDirectMP`

### ۵.۱ ساختار جدید `OWDirectMP.Mod` (جایگزینی `SharedWorldManager.cs` و `OWDirectMPMod.cs`)
فایل‌های `OWDirectMPMod.cs` (۲,۰۷۷ خط) و `SharedWorldManager.cs` (۴,۷۶۷ خط) به ساختار زیر شکسته می‌شوند:

```text
OWDirectMP.Mod/
├── Core/
│   ├── OWDirectMPMod.cs              # نقطه ورود سبک (~۲۵۰ خط): راه‌اندازی کانتینر ماژول‌ها و چرخه Unity
│   ├── ModuleRegistry.cs             # کشف و ثبت ماژول‌های IGameSyncModule و IWorldObjectHandler
│   ├── PatchLifecycleManager.cs      # الهام از QSBPatchManager: ۵ سطح پچ + پرچم PatchGuard.IsRemote
│   └── CompatibilityGate.cs          # بررسی نسخه بازی، DLC، و هش مادهای غیراضطرابی
├── Networking/
│   ├── NetClient.cs                  # سوکت TCP + صف بدون قفل و اتصال به کانال انتخابی UDP در آینده
│   ├── PacketDispatcher.cs           # مسیریاب پکت‌ها بر اساس PacketType به هندلر ماژول مربوطه
│   └── DirtyStateTracker.cs          # بررسی آستانه تغییر (Pos/Rot/Vel/Pitch) پیش از ارسال ۵۰Hz
├── Session/
│   ├── LoopReadyBarrier.cs           # هماهنگی آماده‌باش پس از LoadScene و پیش از جریان زمان
│   ├── WakeUpTimeSync.cs             # تنظیم نرم OWTime.SetTimeScale در بازه ۰.۷..۱.۳ و Fast-Forward
│   ├── MultiplayerSaveManager.cs     # ایزولاسیون ذخیره MP در data_mult.owsave
│   └── HostSettingsReceiver.cs       # اعمال تنظیمات اتاق (نمایش نام‌ها، آیکون سیاره‌ها)
├── World/
│   ├── DeterministicPathResolver.cs  # PreUnparentCache روی OWRigidbody.Awake + DeterministicPath + MD5
│   ├── AstroSyncHelper.cs            # حفظ کامل مبدأ شناور ۱۹ جرم آسمانی + بهبود انتخاب DreamWorld و افزودن AstroObject.Name.EyeOfTheUniverse در فاز ۴
│   ├── WorldSnapshotApplier.cs       # اعمال WorldStateSnapshot و کش پاسخ اولیه
│   ├── DoorsAndElevatorsSync.cs      # تفکیک پچ‌های درها، آسانسورها، کدها و دریچه‌ها
│   ├── RaftsAndWaterSync.cs          # همگام‌سازی قایق‌های Stranger/Dream و قلاب سد
│   ├── ItemsAndSocketsSync.cs        # سوکت‌ها + حمل آزاد/رهاسازی OWItem + بازگشت در قطع اتصال
│   ├── ShipLogAndDialogueSync.cs     # ShipLog، شرایط دیالوگ و حباب‌های گفتگو
│   ├── LightSensorsSync.cs           # پچ SingleLightSensor + پشتیبانی Pitch واقعی
│   ├── QuantumSyncModule.cs          # دید چندنفره، اسنپ‌شات کاوشگر، درهم‌تنیدگی و QuantumMoon
│   ├── HazardsSyncModule.cs          # Anglerfish, Geyser, Tornado, Meteor/Fragment, Jellyfish
│   └── DreamWorldAndEyeModule.cs     # GhostBrain پیشرفته، AlarmTotem، Prisoner و EyeOfTheUniverse
├── Players/
│   ├── RemotePlayerManager.cs        # مدیریت چرخه حیات بازیکن راه دور و ورودی/خروجی
│   ├── RemotePlayerProxy.cs          # نگهداری پروکسی بازیکن، انیماتور، HeadLook و کف زمین
│   ├── ModelTemplateCache.cs         # حفظ بازسازی بصری خالص + استخراج استخوان سر و دست ابزار
│   ├── SpectatorAndRespawn.cs        # دوربین تماشاگر، ShareAid [G] و SpawnFriend
│   └── PlayerMarkersAndAudio.cs      # نشانگرهای ۳بعدی/نقشه و SFX قدم/جت‌پک/ابزار
├── Ship/
│   ├── SharedShipController.cs       # مالکیت صندلی خلبان، حرکت بدون لرزش سرنشین و فیزیک
│   ├── ShipPassengerSeat.cs          # کمربند [B]/[Space] و حمل آزاد درون کابین
│   └── ShipSystemsAndDamageSync.cs   # بدنه، قطعات، رآکتور، چراغ، دریچه، پرتو کشش و ماژول‌ها
├── Tools/
│   ├── ProbeAndLauncherSync.cs       # پروکسی دقیق SurveyorProbe، دوربین، نور و لانچر ثابت
│   └── HandheldToolsSync.cs          # Flashlight, Signalscope, Translator, Marshmallow
├── UI/
│   ├── MPMenuUI.cs                   # منوی F8، پینگ، چت، وضعیت آماده‌باش
│   └── LocalizationService.cs        # بارگذاری JSON ترجمه (حفظ انگلیسی + پشتیبانی فارسی و چندزبانه)
├── API/
│   └── OWDirectMPAPI.cs              # اینترفیس عمومی IOWDirectMPAPI برای مادهای جانبی
└── Diagnostics/
    └── ModDebugBridge.cs             # حفظ کامل پل HTTP روی پورت ۱۸۰۸۰ + اندپوینت‌های تشخیصی جدید
```

### ۵.۲ بهبودهای ساختاری در `OWDirectMP.Shared`، `OWDirectMP.Server` و پروژه تست‌ها
- **`OWDirectMP.Shared`**:
  - بازنویسی `PacketSerializer` با `ArrayPool<byte>.Shared` و کلاس کمکی `PooledPacketWriter` / `SpanPacketReader` برای حذف کامل تخصیص‌های `MemoryStream` در ترافیک ۵۰ هرتز. **قید ساخت و استقرار**: از آن‌جا که `OWDirectMP.Shared.csproj` هدف `netstandard2.0` را بدون هیچ `<PackageReference>` هدف قرار داده، `.NET Framework 4.8` (`net48`) به‌صورت توکار فاقد `ArrayPool<T>`/`Span<T>` است، و تارگت `Deploy` در `OWDirectMP.Mod.csproj` صرفاً `OWDirectMP.Mod.dll` و `OWDirectMP.Shared.dll` را کپی می‌کند، بهره‌گیری از این الگو نیازمند یکی از این سه راهکار است: (۱) افزودن پکیج‌های `System.Buffers` و `System.Memory` به `OWDirectMP.Shared.csproj` همراه با به‌روزرسانی تارگت `Deploy` جهت کپی DLLهای آن‌ها، (۲) هدف‌گذاری چندگانه (`TargetFrameworks` شامل `net48;net8.0`) در `OWDirectMP.Shared` **با مسیرهای سریع `#if NET8_0_OR_GREATER` برای `Span<T>`/`ArrayPool<byte>` و یک مسیر جایگزین (Fallback) بدون وابستگی روی `net48`** (زیرا `net48` بدون `System.Buffers`/`System.Memory` و تغییر `Deploy` این APIها را ندارد)، یا (۳) پیاده‌سازی یک استخر بافر سبک و بدون وابستگی خارجی مستقیماً روی `netstandard2.0`.
  - ارتقای `ProtocolVersion` به `4` با افزودن فیلدهای `CameraPitch` (به `PlayerStatePacket`)، `AngularVelocity` (به `PlayerStatePacket`, `ShipStatePacket`, `RaftSyncPacket`)، پرچم `ClientCapabilities` / `IsHeadlessBot` به `JoinRequestPacket` (جهت تمایز کلاینت بدون‌یونیتی `OWDirectMP.TestBot` و تست‌های خودکار)، و تعریف پکت‌های جدید (`ReadyState`, `TimeScaleSync`, `WorldHashCheck`, `AuthorityLease`, `ItemCarryState`, `ShipDamageState`, `QuantumState`, `HazardEvent`, `SaveStateSync`, `AddonCustomMessage`).
- **`OWDirectMP.Server`**:
  - تقسیم `GameServer.cs` به سرویس‌های کوچک‌تر: `SessionManager`، `AuthorityLeaseManager`، `ReadyBarrierCoordinator`، `WorldHashRegistry`، `LoopClockService` و `PersistentStateStore` (شامل کش چک‌پوینت‌های شبیه‌سازی برای Failover مرجع).
  - افزودن اعتبارسنجی نسخه ماد، DLC و `AddonHashes` در `JoinRequest` (با توجه به این‌که `OWDirectMP.TestBot\Program.cs:36` از پیش `ModVersion = ProtocolConstants.ModVersion` (`"1.3.0"`) را ارسال می‌کند، و محدود کردن معافیت `ModVersion = "test"` در تست‌هایی مانند `TestProtocolV3`/`TestProtocolV4` به حالتی که `GameServer` فقط در صورت همراهی با `IsHeadlessBot = true` یا پرچم صریح سمت سرور `--allow-test-clients` آن را بپذیرد) و اجرای دستور کنسولی جدید `stats` (نرخ پکت/پهنای باند) و `authority` (نمایش مالک فعلی اشیا).
- **`OWDirectMP.TestBot` و `tests/TestProtocolV3` (ارتقا به `TestProtocolV4`)**:
  - حفظ سازگاری یا به‌روزرسانی همگام `TestBot` و `TestProtocolV3` در هر فاز به‌طوری که هیچ تغییری بدون عبور از تست‌های خودکار پروتکل، بارگذاری تست‌بات و بررسی `ModDebugBridge` پذیرفته نشود.

---

## ۶. نقشه راه اجرایی فازبندی‌شده (Phases 0–5)

### فاز ۰ (Phase 0): تثبیت پایه، بازآرایی ماژولار و بهینه‌سازی حافظه (بدون تغییر پروتکل v3)
- **اولویت**: بحرانی (پیش‌نیاز تمام فازهای بعدی) | **پیش‌نیاز**: خط مبنای فعلی `OWDirectMP` v`1.3.0`.
- **تغییرات و فایل‌های هدف**:
  1. شکستن `OWDirectMPMod.cs` و `SharedWorldManager.cs` بر اساس ساختار پوشه بخش ۵.۱ بدون تغییر در بایت‌های سیم پروتکل v3.
  2. پیاده‌سازی `PatchLifecycleManager` (جداسازی پچ‌های `OnModStart` از `OnConnected` و `PatchGuard.IsRemote`) برای جلوگیری از مداخله در تک‌نفره.
  3. جایگزینی `catch { }`های خاموش با لاگر ساختاریافته دارای سطوح خطا و محدودساز نرخ لاگ (Rate-Limited Logger).
  4. بازنویسی داخلی `OWDirectMP.Shared\PacketSerializer.cs` با بهینه‌سازی بافر — از طریق (۱) افزودن `System.Buffers`/`System.Memory` + به‌روزرسانی `Deploy` در `OWDirectMP.Mod.csproj`، (۲) هدف‌گذاری چندگانه `net48;net8.0` در `OWDirectMP.Shared` همراه با `#if NET8_0_OR_GREATER` برای مسیر سریع `Span<T>`/`ArrayPool<byte>` و یک Fallback بدون وابستگی روی `net48` (چون `.NET Framework 4.8` به‌صورت توکار فاقد `ArrayPool`/`Span` بدون `System.Buffers`/`System.Memory` و تغییر `Deploy` است)، یا (۳) استخر بافر بدون وابستگی مستقیم روی `netstandard2.0` — و افزودن `DirtyStateTracker` در `SendLocalStates()` جهت حذف ارسال تکراری ۵۰ هرتزی وقتی بازیکن/سفینه/قایق ثابت است. **هماهنگی با تایم‌اوت‌های فعلی گیرنده**: در `SharedWorldManager.cs` تایم‌اوت قایق برابر `RemoteRaftSyncTimeout = 0.55f` (خط ۳۳۳، کنترل‌شده در خطوط ۲۷۸۲ و ۲۹۶۹)، تایم‌اوت خلبان سفینه برابر `0.65f` (خطوط ۳۴۴ و ۱۰۱۲) و تایم‌اوت روح برابر `1.5f` (خط ۴۵۲۷) است؛ بنابراین تا پیش از جایگزینی این تایم‌اوت‌ها با `AuthorityLease` صریح در فاز ۱+، فاز ۰ باید **یا** کف ضربان Keepalive را برای موجودیت‌های دارای تایم‌اوت فعال روی **`>= 4–5 Hz` (بازه `<= 0.20s–0.25s`)** نگه دارد تا با حاشیه امن زیر `0.55f`/`0.65f` بماند، **یا** هم‌زمان با استفاده از Keepalive `1–2 Hz` مقدار `RemoteRaftSyncTimeout` (`0.55f`) و تایم‌اوت `0.65f` سفینه را صریحاً در فاز ۰ افزایش دهد (مثلاً به `>= 2.0f`).
- **الهام از QSB**: `QSBCore.cs`، `QSBPatchManager.cs`، `QSBNetworkBehaviour.HasChanged()`.
- **ریسک و راه‌کار**: احتمال تغییر ترتیب اجرای Harmony در حین تفکیک فایل‌ها ← راه‌کار: حفظ امضای پچ‌ها و اجرای کامل تست رگرسیون روی `TestProtocolV3` و یک سناریوی واقعی با `OWDirectMP.TestBot` + `ModDebugBridge` (`/health`, `/scene`, `/screenshot`).

### فاز ۱ (Phase 1): پروتکل v4، مسیرهای قطعی، سد آماده‌باش، زمان نرم و ذخیره ایزوله
- **اولویت**: بسیار بالا | **پیش‌نیاز**: فاز ۰.
- **تغییرات و فایل‌های هدف**:
  1. **مسیر قطعی و هش یکپارچگی**: افزودن `DeterministicPathResolver` در `OWDirectMP.Mod\World\` (کش کردن `(SiblingIndex, Parent)` در `OWRigidbody.Awake` پیش از `unparent` مشابه `DeterministicRigidbodyPatches`) + ارسال MD5 فهرست مسیر اشیای صحنه در `WorldHashCheckPacket` به `OWDirectMP.Server\WorldHashRegistry.cs`.
  2. **افزودن دقت حرکتی در پروتکل v4**: افزودن `float CameraPitch` و `NetVec3 AngularVelocity` به `PlayerStatePacket`، `ShipStatePacket` و `RaftSyncPacket`؛ پیاده‌سازی `HeadLookSync` در `RemotePlayerProxy.cs` و تنگ کردن مخروط `SingleLightSensorUpdateIlluminationPatch` به زاویه واقعی.
  3. **سد آماده‌باش و همگام‌سازی نرم زمان**: افزودن `ReadyStatePacket` و `ReadyBarrierCoordinator` در `OWDirectMP.Server` + `LoopReadyBarrier` و `WakeUpTimeSync` (تنظیم `OWTime.SetTimeScale` در بازه `0.7..1.3` و Fast-Forward/Pause امن) در `OWDirectMP.Mod\Session\`.
  4. **ایزولاسیون فایل ذخیره و بررسی نسخه/DLC**: افزودن `MultiplayerSaveManager` (`data_mult.owsave`) + انتقال وضعیت‌های اولیه (`LaunchCodes`, `KnownFrequencies`, `KnownSignals`, `PersistentConditions`, `LoopCount`) در `SaveStateSyncPacket` و سخت‌گیرانه کردن بررسی `ModVersion` و `DlcInstalled` در `GameServer.HandleClientAsync`. در این ساختار، فیلد `ClientCapabilities` / `IsHeadlessBot` به `JoinRequestPacket` پروتکل v4 افزوده می‌شود تا `OWDirectMP.TestBot` (که در `OWDirectMP.TestBot\Program.cs:36` از پیش `ModVersion = ProtocolConstants.ModVersion` یعنی `"1.3.0"` را می‌فرستد) و تست‌های خودکار بدون Unity توسط بررسی `DlcInstalled`/`WorldHashCheckPacket` رد نشوند و `ReadyBarrierCoordinator` را قفل نکنند؛ هم‌زمان، معافیت `ModVersion = "test"` (مانند `tests\TestProtocolV3\Program.cs:389`) در `GameServer` به حالتی محدود می‌شود که یا با `IsHeadlessBot = true` همراه باشد یا پرچم صریح سمت سرور `--allow-test-clients` فعال شده باشد.
- **الهام از QSB**: `DeterministicManager.cs`، `HashErrorAnalysis.cs`، `ServerStateManager.cs`، `WakeUpSync.cs`، `SaveSync/`، `PlayerJoinMessage.cs`.
- **ریسک و راه‌کار**: اگر کلاینتی به دلیل DLC نداشتن یا تفاوت نسخه وارد شود، هش کل دنیا رد می‌شود ← راه‌کار: دسته‌بندی هش به پایه (`SolarSystem_Base`) و الحاقی (`SolarSystem_DLC`) و نمایش دقیق اختلاف مسیرها در لاگ سرور؛ و معافیت کلاینت‌های دارای پرچم `IsHeadlessBot` از چک هش صحنه و انتظار `ReadyBarrier`.
- **راستی‌آزمایی**: توسعه `tests\TestProtocolV3` به تست‌های `WorldHashCheck` (موفق/ناموفق)، `ReadyBarrier`، معافیت `IsHeadlessBot` و `SaveStateSync`؛ تست دو کلاینتی + `TestBot` در لحظه ورود هم‌زمان به حلقه جدید.

### فاز ۲ (Phase 2): آیتم‌های آزاد، کاوشگر واقعی، سفینه کامل و ابزارهای اجتماعی
- **اولویت**: بالا | **پیش‌نیاز**: فاز ۱.
- **تغییرات و فایل‌های هدف**:
  1. **آیتم‌های آزاد و ایمنی قطع اتصال (`ItemsAndSocketsSync.cs`)**: جایگزینی محدودیت فعلی `ItemSocketSyncPacket` با `ItemCarryStatePacket` (`Held`, `Socketed`, `OnGround` با مختصات محلی روی `OWRigidbody`/سکتور) + کش مکان قبلی آیتم جهت بازگرداندن خودکار در `PlayerLeft` (با پرهیز از باگ `HasBeenInteractedWith` موجود در QSB).
  2. **سفینه کامل (`ShipSystemsAndDamageSync.cs`)**: افزودن `ShipDamageStatePacket` برای `ShipHull`، `ShipComponent`، تایمر رآکتور (`ShipReactorComponent`)، چراغ‌ها (`ShipLight`)، دوربین فرود، و همگام‌سازی ماژول‌ها/پایه‌های جداشده (`ShipDetachableModule` / `ShipDetachableLeg`) و حتی `ShipEjectionSystem` (که خود QSB فاقد آن است!).
  3. **کاوشگر و ابزارهای دستی (`ProbeAndLauncherSync.cs`, `HandheldToolsSync.cs`)**: بازسازی بصری `SurveyorProbe` واقعی (جایگزینی کره ساده در `RemotePlayerProxy.cs`)، چرخش دوربین کاوشگر، `ILightSource` واقعی، لانچر ثابت با `AuthorityLease`، به علاوه `Signalscope` (هم‌رسانی فرکانس/سیگنال)، `Translator` (نمایش پرتو اسکن و مارپیچ‌های ترجمه‌شده `NomaiText`) و `Roasting` (چوب و مارشمالو).
  4. **بومی‌سازی و ظاهر (`LocalizationService.cs`, `MPMenuUI.cs`)**: استخراج رشته‌های هاردکد انگلیسی به فایل‌های JSON (از جمله فارسی و انگلیسی) و پشتیبانی اختیاری از رنگ‌بندی/پوسته‌های جت‌پک و لباس.
- **الهام از QSB**: `ItemSync/`، `ShipSync/`، `Tools/`، `RoastingSync/`، `Localization/`، `BodyCustomization/`.
- **ریسک و راه‌کار**: تداخل انیمیشن حمل آیتم یا فانوس با بازیکن محلی ← راه‌کار: استفاده دقیق از `PatchGuard.IsRemote` در پچ‌های `ItemTool` و `DreamLanternItem` (الگوی `ItemRemotePatches` در QSB).
- **راستی‌آزمایی**: سناریوی خودکار با `OWDirectMP.TestBot` برای آزمایش برداشتن طومار/هسته وارپ و قطع ناگهانی اتصال، بررسی `ModDebugBridge` برای آسیب سفینه و تست اسکنر و کاوشگر.

### فاز ۳ (Phase 3): مکانیک‌های کوانتومی، خطرات محیطی و پازل‌های تکمیلی
- **اولویت**: متوسط-بالا | **پیش‌نیاز**: فاز ۲ (به‌ویژه `CameraPitch`، `AuthorityLeaseManager` و `SurveyorProbe`).
- **تغییرات و فایل‌های هدف**:
  1. **سیستم کوانتومی (`QuantumSyncModule.cs`)**: همگام‌سازی وضعیت اشیای کوانتومی (`QuantumStatePacket`)، اشتراک‌گذاری وضعیت دید دوربین و اسنپ‌شات کاوشگر بین کلاینت‌ها (به‌صورت بیتی/گزارشی از سرور بدون نیاز به رندر دوربین از راه دور)، همگام‌سازی درهم‌تنیدگی تماس (`Entanglement`) و مدیریت `QuantumMoon` توسط `WorldAuthorityClientId` (شامل چک تاریکی کل بازیکنان در زیارتگاه).
  2. **خطرات محیطی (`HazardsSyncModule.cs`)**: استفاده از `WorldAuthorityClientId` + پکت‌های سبک `HazardEventPacket` / `EntityTransformBatchPacket` برای: `Anglerfish` (شبیه‌سازی بر پایه صدا/برخورد هر بازیکن)، `GeyserController`، `TornadoController`، `MeteorLauncher` و `FragmentIntegrity` (پوسته Brittle Hollow)، و `JellyfishController`.
  3. **پازل‌ها و رویدادهای پراکنده (`World/`)**: همگام‌سازی پیوسته کشیدن گوی `NomaiInterfaceOrb` در حین حرکت (با `AuthorityLease`، تکمیل‌کننده همگام‌سازی گسسته فعلی `NomaiSlot`)، `PoolSync` (اصلاح استریمینگ حوضچه‌های نومانی)، `ZeroGCave` (تعمیر گره‌های ماهواره)، `SatelliteSync`، `StatueSync` (هم‌زمانی سکانس مجسمه حلقه اول)، `ModelShip` و `ConversationSync` (نمایش نشانگر گفتگو بالای سر بازیکن/NPC و هم‌رسانی `DialogueCondition`).
- **الهام از QSB**: `QuantumSync/`، `Anglerfish/`، `GeyserSync/`، `TornadoSync/`، `MeteorSync/`، `JellyfishSync/`، `OrbSync/`، `PoolSync/`، `ZeroGCaveSync/`، `SatelliteSync/`، `StatueSync/`، `ModelShip/`، `ConversationSync/`.
- **ریسک و راه‌کار**: مصرف پهنای باند بالا در صورت ارسال مداوم همه شهاب‌سنگ‌ها یا قطعات Brittle Hollow ← راه‌کار: فقط ارسال رویدادهای گسسته (`MeteorLaunch` + `FragmentIntegrity` با آستانه تغییر) و اجرای فیزیک مسیر بالستیک به‌صورت محلی با تایم‌استمپ همگام.
- **راستی‌آزمایی**: تست با `ModDebugBridge /warp` به `BrittleHollow`، `DarkBramble` و `QuantumMoon` با دو کلاینت + `TestBot` و بررسی تطابق وضعیت در `/state`.

### فاز ۴ (Phase 4): تکمیل `EchoesOfTheEye` (DLC) و توالی پایانی `EyeOfTheUniverse`
- **اولویت**: متوسط | **پیش‌نیاز**: فاز ۳.
- **تغییرات و فایل‌های هدف**:
  1. **ارتقای کامل Stranger و DreamWorld (`DreamWorldAndEyeModule.cs`)**:
     - جایگزینی `GhostSyncPacket` ساده فعلی با الگوی Action/Sensor (گزارش حسگرهای نور/صدای همه کلاینت‌ها به `WorldAuthorityClientId`، ارسال تغییر وضعیت اکشن/هدف/گرفتن بازیکن و حرکت صاف).
     - افزودن بخش‌های غایب DLC از `OWDirectMP`: `AlarmTotem` و `AlarmBell` (چک دید/نور همه بازیکنان)، `GrappleTotem`، `DreamWorldFakePlayer` (کالبد خوابیده کنار آتش هنگام ورود به شبیه‌سازی)، و بخش‌های غایب پایان‌بندی `Prisoner` شامل `PrisonerBrain`، `PrisonerBehaviourCueMarker` (`QSBPrisonerMarker`) و مشعل بینایی `VisionTorchItem` (`VisionTorch`) — لازم به ذکر است که `PrisonCellElevator` (`WorldObjectKind.PrisonCellElevator` / `PrisonCellElevPatch`) و `Sarcophagus` (`WorldObjectKind.Sarcophagus` / `SarcophagusUpdatePatch`) از قبل در `OWDirectMP` پیاده‌سازی و در `TestProtocolV3` آزمایش شده‌اند و در این فاز صرفاً در قالب معماری جدید ماژولار حفظ و تکمیل می‌شوند.
  2. **پایان بازی (`EyeOfTheUniverse`)**:
     - پکت `EyePhasePacket` برای ردیابی مراحل ۷گانه (`AboardVessel` تا `JamSession` به همراه گذار `EyeState.ZoomOut` از `ZoomOutMessage`)، و افزودن `AstroObject.Name.EyeOfTheUniverse` به `AstroSyncHelper.SupportedNames` (که هم‌اکنون ۱۹ جرم را پوشش می‌دهد و با وجود پذیرش `OWScene.EyeOfTheUniverse` در `OWDirectMPMod.IsPlayableScene`، فاقد مرجع `EyeOfTheUniverse` است).
     - دروازه هم‌زمانی `GalaxyMap` (منتظر ماندن برای تمام بازیکنان پیش از Zoom Out)، `ForestOfGalaxies` (چک چراغ‌قوه و کاوشگر همه بازیکنان + کلون‌ها)، `InstrumentSync`، `MaskSync` (پرواز دسته‌جمعی شاتل Solanum) و `Tomb` (همگام‌سازی ملاقات با Prisoner در صورت نصب DLC).
- **الهام از QSB**: کل ۲۰ زیرپوشه `EchoesOfTheEye/` (به‌ویژه `Ghosts/`، `AlarmTotemSync/`، `DreamWorld/`، `Prisoner/`) و کل ۶ زیرپوشه `EyeOfTheUniverse/`.
- **ریسک و راه‌کار**: اگر همه بازیکنان هم‌زمان در DreamWorld نباشند، شبیه‌ساز مرجع `GhostBrain` باید از بین بازیکنان حاضر در همان منطقه انتخاب شود ← راه‌کار: تفکیک `AuthorityScope` در `AuthorityLeaseManager` سرور بین `SolarSystem`، `DreamWorld` و `EyeOfTheUniverse`.
- **راستی‌آزمایی**: تست پروتکل `EyePhasePacket` و `AuthorityScope` در `TestProtocolV4` و آزمایش میدانی در صحنه‌های `RingWorld`/`DreamWorld` و `EyeOfTheUniverse` با `ModDebugBridge`.

### فاز ۵ (Phase 5): انتقال دوکاناله (TCP + UDP)، API عمومی مادینگ و تله‌متری پیشرفته
- **اولویت**: تکمیلی / بهینه‌سازی مقیاس‌پذیری | **پیش‌نیاز**: فازهای ۰ تا ۴.
- **تغییرات و فایل‌های هدف**:
  1. **انتقال هیبریدی TCP + UDP**: حفظ TCP برای اتصال، دست‌دهی، `WorldStateSnapshot`، چت و رویدادهای قطعی (`WorldObjectState`، `ItemCarryState`، `ShipLog`) و افزودن کانال اختیاری UDP نامطمئن با شماره ترتیب (Sequence Number) برای ترافیک ۵۰ هرتز (`PlayerState`, `ShipState`, `RaftSync`, `GhostSync`, `ProbeState`) جهت حذف کامل Head-of-Line Blocking، همراه با Fallback خودکار به TCP در شبکه‌هایی که UDP مسدود است.
  2. **پالایش مکانی (Interest Management)** در `OWDirectMP.Server`: کاهش نرخ ارسال پکت‌های حرکتی بازیکنان موجود در سیاره‌های دورتر از ۵۰ هرتز به ۱۰ هرتز (حفظ ۵۰ هرتز فقط برای بازیکنان هم‌سکتور یا نزدیک).
  3. **API عمومی مادینگ (`OWDirectMP.Mod\API\OWDirectMPAPI.cs`)**: عرضه `GetApi()` با اینترفیس `IOWDirectMPAPI` (مشابه `IQSBAPI` اما با پیام‌های باینری سبک بدون `BinaryFormatter` ناامن)، به علاوه ثبت مادهای اجباری/اختیاری و همگام‌سازی `CustomData`.
  4. **دیباگ و پایش زنده (`Diagnostics/`)**: پنل تله‌متری درون‌بازی (پهنای باند، جیتِر، مالکیت هر شیء، هش‌های همگام‌سازی) و گسترش اندپوینت‌های `ModDebugBridge` برای بازگرداندن وضعیت کامل `Authority` و `WorldHash`.
- **الهام از QSB**: `QSB\API\` (`IQSBAPI`, `AddonDataManager`)، `DebugGUI`، `kcp2k` Unreliable Channel، `QSB-NH`.
- **ریسک و راه‌کار**: ریسک عدم دسترسی پورت UDP در برخی فایروال‌ها یا VPNها ← راه‌کار: مذاکره قابلیت UDP در `JoinRequest`/`JoinResponse` و برگشت بی‌درنگ و شفاف به حالت تمام-TCP در صورت نرسیدن بسته‌های UDP تست.
- **راستی‌آزمایی**: بنچمارک استرس در `TestProtocolV4` با ۱۰ `TestBot` هم‌زمان (بررسی نرخ تخصیص حافظه صفر در حلقه ارسال، افت تاخیر P99 در کانال UDP و تست یک مود مصرف‌کننده نمونه مشابه `APITestMod`).

---

## جمع‌بندی نهایی
مطالعه کامل هر ۸ پروژه `QSB.sln` و ۴۹ زیرپوشه `QSB/` در کنار بررسی دقیق `OWDirectMP` نشان می‌دهد که نقطه قوت راهبردی `OWDirectMP` در **سرور اختصاصی مستقل `.NET 8`، اتصال مستقیم IPv4، تبدیل مختصات `AstroSyncHelper`، بازسازی بصری امن `ModelTemplateCache`، سفینه اشتراکی واقعی، و زنجیره تست خودکار `TestProtocolV3`/`TestBot`/`ModDebugBridge`** نهفته است. با اجرای گام‌به‌گام فازهای ۰ تا ۵ — بدون کشیدن وابستگی‌های سنگین Steamworks، Mirror یا IL Weaving به درون پروژه — `OWDirectMP` می‌تواند پایداری، غنای گیم‌پلی و پوشش کامل دنیای پایه و DLC را در حد استاندارد QSB به دست آورد و در عین حال سریع‌تر، سبک‌تر و قابل‌میزبانی‌تر باقی بماند.
