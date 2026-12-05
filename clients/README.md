# ZipCloud native client

Cross-platform client for the ZipCloud control plane. The UI is shared; the desktop and
Android heads only provide the platform bootstrap.

```
clients/
├── ZipCloud.Client/       typed HTTP client for the control plane
├── ZipCloud.App/          shared Avalonia views and view models
├── ZipCloud.Desktop/      Windows, macOS and Linux head
└── ZipCloud.Mobile/       Android head
```

## Requirements

- .NET 8 SDK
- For Android: the `android` workload, JDK 17, Android SDK platform 34 and build tools 34

```bash
dotnet workload install android
```

## Desktop

```bash
dotnet run --project clients/ZipCloud.Desktop/ZipCloud.Desktop.csproj
```

## Android

```bash
dotnet build clients/ZipCloud.Mobile/ZipCloud.Mobile.csproj \
  -p:AndroidSdkDirectory="$ANDROID_SDK_ROOT" \
  -p:JavaSdkDirectory="$JAVA_HOME"
```

The signed APK is written to
`clients/ZipCloud.Mobile/bin/Debug/net8.0-android/com.zipcloud.console-Signed.apk`.

The emulator uses `http://10.0.2.2:5080` by default so it can reach a control plane on the
host. Cleartext HTTP is enabled for local development; use HTTPS for deployed control planes.

## Sign-in

The client supports the development identity, service API keys and the provider list exposed by
`/api/auth/config`. The control-plane URL is editable on the sign-in screen and is remembered for
the session.

## Tests

```bash
dotnet test clients/ZipCloud.Client.Tests/ZipCloud.Client.Tests.csproj
```
