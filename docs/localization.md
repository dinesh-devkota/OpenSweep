# Interface languages

Both apps default to the system display language. You can switch back to **Follow system** at any time. The apps use local resources and need no translation service or language downloads.

| Platform | Change language | Saved choice |
| --- | --- | --- |
| Windows | Settings → Appearance → Language | The `Language` element in the existing settings XML |
| Android | Device → Language | The `language` preference in `appearance` |

Windows checks the system UI language at startup. Android uses Android resource matching. Simplified and Traditional Chinese are distinct choices. For example, zh-CN and zh-SG use Simplified Chinese, while zh-TW, zh-HK and zh-MO use Traditional Chinese. An explicit script such as zh-Hant takes precedence. English is the default resource language.

Windows waits for active maintenance tasks to finish before allowing a change of display language. It then rebuilds the cached pages and resets previous scan results. Checked cleaner item IDs and other saved preferences are preserved. Android recreates the activity with the selected locale. Daily scan notifications use the same preference.

Windows system dialogs, third-party output such as installer messages, and the original license can remain in their own languages.

## Add or review a translation

- Windows embeds `src/OpenSweep/Languages/*.xml` in the portable executable. Use `en.xml` as the key reference, preserve format arguments and line breaks, and add the native language name in `Core/Loc.cs`. WPF uses `Strings.` resource keys. C# uses `Loc.T` for plain text and `Loc.F` for formatted messages.
- Android uses `android/app/src/main/res/values*`. Keep the same string names, array order, numbered arguments and locale-specific plural forms. Register choices in `AppLanguage.java` and keep native names in `values/language.xml`. The Traditional Chinese directory uses the script qualifier `values-b+zh+Hant`.
- Keep preference IDs, file paths, package names, command arguments and operation results independent of translated labels.

## Build and verify

From the repository root on Windows with the .NET 8 SDK, build the portable executable and run the regression tests.

```powershell
./build.ps1 -NoInstaller
dotnet run --project tests/OpenSweep.RegressionTests -c Release
```

For Android, use JDK 17 or a compatible newer JDK, Android SDK platform 36 and build tools 35.0.0.

```powershell
Set-Location android
./gradlew.bat :app:testDebugUnitTest :app:lintDebug :app:assembleDebug :app:assembleDebugAndroidTest
```

The Windows executable is in `dist`. The Android debug APK in `android/app/build/outputs/apk/debug` has a separate application ID. On a test device, check the language picker, restart the app, restore the system default and try a right-to-left locale. The device regression runner also checks the language preference and notification resources.
