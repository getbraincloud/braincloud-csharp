# brainCloud C# Client Library

Thanks for checking out [brainCloud](https://getbraincloud.com/)! This repository contains the client library for brainCloud projects that make use of C# including **Unity** and **Godot**.

Navigate to:
- [Latest Release](#latest-release)
- [Unity Installation Guide](#unity-installation-guide)
- [Godot Installation Guide (C# Only)](#godot-installation-guide-c-only)
- [Direct Connect: Encryption and Export Compliance](#direct-connect-encryption-and-export-compliance)
- [Troubleshooting](#troubleshooting)
- [brainCloud Client Q&A](#braincloud-client-qa)

Here are a few handy links to get you started:

- You can learn all about brainCloud and find a few tutorials here:
    - https://docs.braincloudservers.com/learn/introduction/
- The brainCloud API Reference can be found here:
    - https://docs.braincloudservers.com/api/introduction
- Check out our Unity Bootcamp tutorial series, a free video course on how to use brainCloud in the Unity engine:
    - https://bootcamp.braincloudservers.com/ 
- We have a repository full of examples done in Unity that can be found here:
    - https://github.com/getbraincloud/examples-unity/#braincloud-unity-examples
- And a repository for Godot examples here:
    - https://github.com/getbraincloud/examples-godot/#braincloud-godot-examples
- If you haven't signed up or you want to log into the brainCloud portal, you can do so here:
    - https://portal.braincloudservers.com/
- The git for the custom package to install via Unity's package manager can be found here:
    - https://github.com/getbraincloud/braincloud-unity-package/#braincloud-unity-custom-package

## Unity Installation Guide

> [!IMPORTANT]
> **Coming from our Unity BootCamp?**
> 
> The video originally showed you a table that linked to the Releases page to download the library's `.unitypackage` file. You can still do so by clicking [Releases](https://github.com/getbraincloud/braincloud-csharp/releases) here or on the sidebar, but you now also install the brainCloud Client Library even more easily by using Unity's Package Manager. Continue reading along to find out how!

There are two methods to install the brainCloud library for your Unity project:

### Package Manager

With your Unity project open:
1. Open `Window > Package Manager`
2. In the new window, click the big **+** icon in the top-left, then click **Add package from git URL...**
3. In the **URL** field, paste, and then click **Add**, this link:
    - https://github.com/getbraincloud/braincloud-unity-package.git

After it installs you should see **Packages - bitHeads Inc** with **brainCloud** underneath it in the Package Manager.

When a new update gets pushed, you can simply hit the **Update** button in the bottom-right of the window.

### .unitypackage Installation

With your Unity Project open, open the **brainCloudClient_unity_X.X.X.unitypackage** file and click the import prompt.

**Note**: The plugin has gone through major updates since the brainCloud 4.7 release, please refer to the appropriate plugin guide. 

### Updating

Whether you update with the .unitypackage or via the Package Manager, make sure to delete your old brainCloud settings files first.

If you're using an older version of the library then the settings will be located in the `Assets > BrainCloud > Resources` folder:
- `Assets > BrainCloud > Resources > BrainCloudSettings_X_X_X`
- `Assets > BrainCloud > Resources > BrainCloudEditorSettings_X_X_X`

Newer versions of the library going forward will have the settings files under the `BrainCloud > Unity` folder:
- `Assets > BrainCloud > Unity > Resources > BrainCloudSettings_X_X_X`
- `Assets > BrainCloud > Unity > Editor > Resources > BrainCloudEditorSettings_X_X_X`

If you plan on installing brainCloud via the Package Manager you must delete the old root brainCloud library files folder under `Assets > BrainCloud` in your Unity project. You must also delete the the brainCloud plugin files. Here are all of the brainCloud library files & folders to delete:
- `Assets > BrainCloud`
- `Assets > Plugins > Android > brainCloudUnity`
- `Assets > Plugins > iOS > RegionLocaleNative`
- `Assets > Plugins > iOS > BrainCloudDirectCrypto`
- `Assets > Plugins > macOS > BrainCloudDirectCrypto`

If you do not have any additional Plugins then it is safe to delete the root `Assets > Plugins` folder.

#### Upgrading to 5.9.3 and Newer

If you're using a custom Json deserializer (as in, you're not using the included **JsonFx** library or Unity's **JsonUtility**) and are coming across issues with deserializing Json number values, then please refer to [I'm having an issue with Json deserialization](#im-having-an-issue-with-json-deserialization) under [Troubleshooting](#troubleshooting).

#### Upgrading to 4.7 and Newer

1. If you used or called upon the **BrainCloudSettingsDLL** or the **BrainCloudEditorSettingsDLL** before, these have been replaced with **BrainCloudPlugin** and **BrainCloudPluginEditor** respectively. You may have some new errors where you hadn't before. You will need to delete your current brainCloud plugin scripts and make adjustments for the new plugin.

2. BrainCloudPlugin and BrainCloudPluginEditor now only have readable values for security purposes. They do not have writeable values, so you may need to change some of your logic. The readable values are:
    - DispatcherURL 
    - AppId 
    - AppSecret 
    - AppIdSecrets
    - AppVersion

2. The app version is now handled through the Player Settings.

3. You no longer need to Enable Logging in code, you can toggle it on and off logging with the check box in the plugin window. This needs to be done in before running your app. 

4. To sign into other apps you will need to sign out and sign in to the new app for security purposes.

5. The plugin now has a Version number we will update when future changes are made.

#### Upgrading to 4.6 and Newer

Once you install with the `.unitypackage` file, you will need to configure a few settings from the brainCloud menu. If you don't see a brainCloud menu, click any menu bar entry to get Unity to refresh the list of menus.

1. Open brainCloud and select Settings

![screenshot](/_screenshots/1_EditorSelectSettings.png?raw=true)

2. Signup or Login to brainCloud

![screenshot](/_screenshots/2_Login.png)

3. Select your team and your app

![screenshot](/_screenshots/3_SelectTeamAndApp.png?raw=true)

4. With your app selected, debug information will now appear in the debug tab when the game is running

![screenshot](/_screenshots/4_ViewDebugContent.png?raw=true)

---

## Godot Installation Guide (C# Only)

Initial support has been implemented to make this library compatible for those developing C# projects in Godot. Here's a guide on how to get brainCloud up and running in a Godot project:

1. Download the release package **brainCloudClient_csharp_X.X.X.zip** and extract the **BrainCloud** folder into the Godot project directory. The client library should be visible in **FileSystem** window within the Godot Editor.

![screenshot](/_screenshots/GodotProjectFileSystem.png)

2. Install the **brainCloud** addon from the Godot Asset Library and enable it. In its editor dock, log in, pick your team and app, and Save. It writes `addons/braincloud/braincloud.cfg` and `.braincloud/build_profile.gd`, both added to `.gitignore`.

3. Create a new script to act as the brainCloud manager; in the `_Ready()` function of this script, create a new `BrainCloudWrapper` and call `Init()`, which reads the dock's config.

4. In order to receive responses, be sure to call `BrainCloudWrapper.Update()` from the `_Process(double delta)` function of this script.

```csharp
BrainCloudWrapper _bc = null;

public override void _Ready()
{
    _bc = new BrainCloudWrapper();
    _bc.Init(); // reads addons/braincloud/braincloud.cfg
    _bc.Client.EnableLogging(true);

    GD.Print("brainCloud client version: " + _bc.Client.BrainCloudClientVersion);
}

public override void _Process(double delta)
{
    _bc.Update();
}
```

5. This script is now ready to handle brainCloud requests throughout the rest of the app. Functions for authentication and other brainCloud services can be defined here and called from other scripts/scenes in your Godot project.

6. To make the script accessible from any scene, use Godot's **Autoload** feature. Go to `Project > Project Settings` from the Godot editor, then switch to the **Autoload** tab. From here, find the script by typing in its path, or clicking the directory icon to browse project files. Give the Autoload node a name (we used BCManager), then add it to the list.

![screenshot](/_screenshots/GodotAutoloadSingleton.png)

The newly created script should be ready to act like a singleton/global variable! Any node/script/scene in the project can access this via `GetNode<BCManager>("/root/BCManager")` to make calls/references to this script, for example: `GetNode<BCManager>("/root/BCManager").RequestAnonymousAuthentication()`

---

## .NET Setup

The SDK includes the setup panel in `tools/setup` (needs the .NET 8 runtime or newer). Run it with your project folder, where the `.csproj` is:

```sh
tools/setup/braincloud-setup path/to/MyGame        # macOS / Linux
tools\setup\braincloud-setup.cmd path\to\MyGame    # Windows
```

Log in, pick your team and app (and any child apps), and close the panel. It writes `braincloud.cfg` and `BrainCloudTuning.cs` into the project, adds both to `.gitignore`, and copies the config to the build output (SDK-style projects; otherwise set `braincloud.cfg` to copy to the output yourself). Then:

```csharp
var bc = new BrainCloudWrapper();
bc.Init();
```

Keep the two files together when sharing the project with a teammate or build machine. CI can rewrite the config with `braincloud-setup <project folder> --refresh`.

---

## Direct Connect: Encryption and Export Compliance

With lobby **direct connect**, the players in a small lobby connect to each other peer to peer instead of through a relay server. Their traffic is always protected, in one of two ways:

| Mode | What it protects against | Included in the library |
| --- | --- | --- |
| **Authenticated** (`hmac-sha256`) | No one can forge, change or replay a player's packets, but anyone on the network path can read them, as they can with relay traffic sent over plain UDP | Always |
| **Encrypted** (`chacha20-poly1305`) | The same, and the packets cannot be read | Only if you turn it on (below) |

brainCloud uses encryption when every member of the lobby can, and authentication otherwise. A lobby type can require encryption: under **Design > Multiplayer > Lobbies**, open the lobby type, go to its **Direct Connect** tab and tick **Require encryption**. A lobby of that type whose members cannot all encrypt then uses its relay server instead of connecting directly.

### Turning encryption on

The library's encryption is compiled only when your project defines the scripting symbol `BRAINCLOUD_DIRECT_CONNECT_ENCRYPTION`. Without it, the library contains no encryption code at all.

- **Unity:** in **Project Settings > Player > Other Settings**, add `BRAINCLOUD_DIRECT_CONNECT_ENCRYPTION` to **Scripting Define Symbols** (under **Script Compilation** in recent versions of Unity, **Configuration** in older ones). Define symbols are set **per platform**, so add it for every platform you build (for example Android, iOS and Standalone). It works the same whether you installed brainCloud with the Package Manager or the `.unitypackage`.
- **Godot (C#) and .NET:** add it to your project's `DefineConstants`, for example `<DefineConstants>$(DefineConstants);BRAINCLOUD_DIRECT_CONNECT_ENCRYPTION</DefineConstants>`, and build the brainCloud library from source.

If you define it for some platforms and not others, a lobby that mixes players from both uses authentication only, unless its lobby type requires encryption.

### Where the encryption comes from

With the symbol defined, the library encrypts with the operating system's ChaCha20-Poly1305 where it can, and compiles in its own implementation only for builds that may need it:

| Build | Encryption used | Library's own compiled in |
| --- | --- | --- |
| Unity players for macOS, and for iOS, tvOS and visionOS with Unity 2021.3 or later | Apple's CryptoKit, through the brainCloud plugin | No |
| Godot (C#) and .NET 8 or later, for macOS | .NET's own, which is CryptoKit | No |
| Godot (C#) and .NET 9 or later, for iOS, tvOS and Mac Catalyst | .NET's own, which is CryptoKit | No |
| Godot (C#) and .NET 8 or later, for other platforms | .NET's own where the operating system has it (for example Windows 11 and Linux), otherwise the library's (for example Windows 10) | Yes |
| Unity for other platforms, Unity before 2021.3 on iOS and tvOS, the Unity Editor, and Godot or .NET before the versions above | The library's own | Yes |

**Unity plugin.** On Apple platforms Unity uses a small plugin that ships with brainCloud and is included in your build only when the symbol is defined:

- **iOS, tvOS and visionOS:** `Plugins/iOS/BrainCloudDirectCrypto.swift`, which Unity adds to your Xcode project. Unity builds Swift plugins from 2021.3.
- **macOS:** `Plugins/macOS/BrainCloudDirectCrypto.bundle`, built for both Apple silicon and Intel Macs. Sign it with the rest of your app when you sign for the Mac App Store or for notarization.

Define the symbol in **Scripting Define Symbols** (above), not only in a `csc.rsp` file: Unity includes the plugin based on Player Settings. The Unity Editor always uses the library's own encryption, so Play mode behaves the same whichever platform is selected.

**Godot iOS.** Godot 4.4 to 4.7 create C# projects for .NET 8, which has no ChaCha20-Poly1305 on iOS. To use CryptoKit, set `<TargetFramework>net10.0</TargetFramework>` (the current long-term support release; .NET 9 also works) in your project's `.csproj`. On .NET 8 your iOS export uses the library's own encryption.

**Other .NET builds for Apple platforms.** A .NET app for macOS built with a plain target framework such as `net8.0` (rather than `net8.0-macos`) cannot be recognised as an Apple build when it compiles, so it gets the library's own encryption as a fallback. Define `BRAINCLOUD_DIRECT_CONNECT_OS_ENCRYPTION_ONLY` as well to leave it out: the build then uses only the operating system's encryption, and a device without it cannot encrypt.

**Older devices.** CryptoKit needs iOS or tvOS 13, or macOS 10.15. On an older device, a build without the library's own encryption cannot encrypt, so its lobbies use authentication only, or the relay server if the lobby type requires encryption.

### App store export compliance

App stores ask whether your app uses encryption. Apple, for example, asks whether your app implements standard encryption algorithms "instead of, or in addition to" the operating system's own, and uses the answer to decide what export compliance documentation you must provide. Your answer depends on what your game includes, and whether the symbol above is defined is part of that:

- **Without `BRAINCLOUD_DIRECT_CONNECT_ENCRYPTION`**, direct connect uses cryptography only to authenticate packets and to derive the keys for that (HMAC-SHA256 and HKDF-SHA256). Under US and EU export rules, cryptography limited to authentication and data integrity is generally not treated as encryption, and Apple's questionnaire lists encryption "limited to authentication" among its exemptions.
- **With `BRAINCLOUD_DIRECT_CONNECT_ENCRYPTION`, in a build that does not compile in the library's own encryption** ([table above](#where-the-encryption-comes-from)), direct connect encrypts only with the operating system's own encryption. On Apple's questionnaire, that is using "the encryption within Apple's operating system", for which Apple asks for no export compliance documentation.
- **With `BRAINCLOUD_DIRECT_CONNECT_ENCRYPTION`, in any other build**, your game contains a standard encryption algorithm (ChaCha20-Poly1305, RFC 8439) implemented in the library rather than taken from the operating system. Check what the stores you publish in ask about that.

The rest of your game matters too: other features, plugins and SDKs can each change the answer.

**This is not legal advice.** You are responsible for your app's export compliance answers. Check Apple's [Complying with Encryption Export Regulations](https://developer.apple.com/documentation/security/complying-with-encryption-export-regulations) and [Overview of export compliance](https://developer.apple.com/help/app-store-connect/manage-app-information/overview-of-export-compliance), and other stores' requirements for the stores you publish in, and ask your own advisers if you are unsure.

## Troubleshooting

#### App ID not set

Verify you've set up the app ID and app secret correctly when initializing the BrainCloudWrapper or BrainCloudClient.

#### Platform not enabled

Verify you've enabled your platform on the brainCloud portal. If you're running from the Unity editor, you'll need to enable either **Windows** or **Mac OS** to be able to run in the editor.

#### I'm having an issue with Json deserialization

Starting with version 5.9.3 we've added the `JsonParser` class to the brainCloud C# client library in order to improve on memory management and CPU cycles. As part of this change, `SuccessCallback` and `FailureCallback` from your API calls now receive the raw Json string values that brainCloud sends. If you are using **JsonFx** included with the C# client library or Unity's **JsonUtility** class, you shouldn't have issues with deserializing your Jsons strings during `SuccessCallback` or `FailureCallback`.

However, if you're using a Json deserializier that is more strict than JsonFx or JsonUtility with deserializing values, it can lead to situations where the deserialization can fail due to Json number values are no longer being normalized (i.e., converting `1.0` to `1`).

For these situations we have added the `JSON_COMPATIBILITY_FLAG` that should normalize the values again for your callbacks. You can enable this by:

1. Including `JSON_COMPATIBILITY_FLAG` as a conditional compilation symbol or as a Scripting Define symbol in Unity (`Player Settings > Other Settings > Scripting Define Symbols`).

OR

2. Edit `BrainCloudComms` directly (`BrainCloud > Client > BrainCloud > Internal > BrainCloudComms.cs`) to uncomment the commented out define for `JSON_COMPATIBILITY_FLAG` on line 6.
    - Note: If you have the brainCloud C# client library installed in the Package Manager in Unity, you will receive warnings for doing this. It should still compile in your builds but if you go to update the package in the Package Manager this change will be overwritten. Changes like this also won't be able to be committed to Git.

Doing this will remove some of the memory and CPU improvements due to reintroducing old behaviour where Json values were consequently being normalized. The tradeoff is that your Json strings should now be coming through `SuccessCallback` and `FailureCallback` and being processed by your custom deserializers as expected before version 5.9.3.

If you would like to read more about JsonParser and possible solutions for handling your Json deserialization, you can do so [here](https://help.getbraincloud.com/en/articles/14627974-jsonparser-json-serialization-issues).

**If you're still having issues then log into the brainCloud Portal and give us a shout through our internal help system (The blue "Ask Support" button on the top-right, next to your profile icon)!**

---

## brainCloud Client Q&A

brainCloud is a ready-made back-end platform for the development of feature-rich games, apps and things. brainCloud provides the features you need — along with comprehensive tools to support your team during development, testing and user support.

brainCloud consists of:
- Cloud Service – an advanced, Software-as-a-Service (SaaS) back-end
- Client Libraries – local client libraries (SDKs)
- Design Portal – a portal that allows you to design and debug your apps
- The brainCloud Architecture:

![architecture](/_screenshots/bc-architecture.png?raw=true)

#### What's the difference between the BrainCloudWrapper and the BrainCloudClient?

**BrainCloudWrapper** contains quality of life improvements and handles the initialization and update for **BrainCloudClient**. It will act as a bridge between your app's front-end and the brainCloud APIs. It also helps with some platform specific functionality such as serializing the user's login ID on an Android or iOS device.

![wrapper](/_screenshots/bc-wrapper.png?raw=true)

It is recommended to use the Wrapper by default!

#### How do I initialize brainCloud?

The following example shows how you can initialize brainCloud through the `BrainCloudWrapper`:
```csharp
BrainCloudWrapper _bc = null; // You may want this to be a static instance

public void InitializeBrainCloud()
{
    _bc = new BrainCloudWrapper("YourWrapperName"); // You can optionally set a wrapper name
    _bc.Init(); // reads the config brainCloud setup wrote (see .NET Setup)
}
```

Without a setup config you can pass the app values yourself: `_bc.Init(url, secretKey, appId, version)`.

Then make sure in an Update loop you call `BrainCloudWrapper.Update()` so that brainCloud requests and responses are managed properly:

```csharp
public void YourUpdateLoop(double dt)
{
    _bc.Update();
}
```

This also works in Godot as seen in the [Godot Installation Guide](#godot-installation-guide-c-only) above.

In Unity `BrainCloudWrapper` is a **MonoBehaviour** object so you can either attach it to a GameObject in the editor or create it when needed:
```csharp
BrainCloudWrapper _bc = null;

private void Start()
{
    GameObject go = new GameObject();
    _bc = go.AddComponent<BrainCloudWrapper>();
    _bc.WrapperName = "YourWrapperName";
    _bc.Init(); // The app data is taken from the brainCloud Unity Plugin through the Settings config

    DontDestroyOnLoad(go); // Make sure the GameObject doesn't get destroyed!
}
```

Since it is a MonoBehaviour the Update function will be called automatically by Unity.

If you're initializing the Wrapper manually then your app's information can be found on the brainCloud Portal in your app's dashboard under `App > Design > Core App Info > Application IDs`.

![wrapper](/_screenshots/bc-ids.png?raw=true)

`BrainCloudWrapper.WrapperName` prefixes serialized operations that the Wrapper calls. You should set the wrapper name if you plan on having multiple instances of brainCloud running.

#### Newly upgraded?

If your app is already live, you should **NOT** specify the wrapper name otherwise the library will look in the wrong location for your user's stored anonymousID and profileID information. Only add a name if you intend to alter the save data.

#### App Version

Make sure you set the app version properly. Using a version less than your minimum app version on brainCloud will prevent the user from accessing the service until they update their app to the lastest version you have provided them.

![wrapper](/_screenshots/bc-minVersions.png?raw=true)

#### How do I authenticate a user with brainCloud?

The simplest form of authenticating with brainCloud Wrapper is an Anonymous Authentication.

```csharp
_bc.AuthenticateAnonymous(successCallback, failureCallback);
```

This method will create an account, and continue to use a locally saved anonymous ID.

Your success and failure callbacks inherit from `IServerCallback` and contain the functions needed to react to the brainCloud Server response.

To login with a specfic anonymous ID, you can use the brainCloud Client:
```csharp
_bc.Client.AuthenticationService.setAnonymousId(anonymousId); // You can re-use an Anon ID
_bc.Client.AuthenticationService.setAnonymousId(_bc.Client.AuthenticationService.generateAnonymousId()); // Or generate a new one
_bc.Client.AuthenticationService.AuthenticateAnonymous(forceCreate, callback);
```

Setting `forceCreate` to false will ensure the user will only login to an existing account. Setting it to true, will allow the user to register a new account.

#### How do I attach an email to a user's brainCloud profile?

After having the user create an anonymous with brainCloud, they are probably going to want to attach an email or username, so their account can be accessed via another platform, or when their local data is discarded. You can do so like this:
```csharp
_bc.IdentityService.attachEmailIdentity(email, password, callback);
```

There are many authentication types. You can also merge profiles and detach idenities. See the brainCloud documentation for more information:
http://getbraincloud.com/apidocs/apiref/?java#capi-auth

#### TimeUtil

Most of our APIs suggest using UTC time, so we have added utility functions for better handling of local and UTC time. These extend **DateTime**'s and **DateTimeOffset**'s functionality when importing from the `BrainCloud` namespace.
```csharp
DateTime.UTCDateTimeToUTCMillis();          // Converts the DateTime UTC time value into a long representing milliseconds
long.UTCMillisToUTCDateTime();              // Converts long value (which should represent milliseconds) into a DateTime UTC time value
DateTime.LocalTimeToUTCTime();              // Converts a DateTime local time value into a DateTime UTC time value
DateTime.UTCTimeToLocalTime();              // Converts a DateTime UTC time value into a DateTime local time value
DateTimeOffset.DateTimeOffsetToUTCMillis(); // Converts the DateTimeOffset UTC time value into a long representing milliseconds
long.UTCMillisToDateTimeOffset();           // Converts long value (which should represent milliseconds) into a DateTimeOffset UTC time value
DateTimeOffset.LocalTimeToUTCTime();        // Converts a DateTimeOffset local time value into a DateTimeOffset UTC time value
DateTimeOffset.UTCTimeToLocalTime();        // Converts a DateTimeOffset UTC time value into a DateTimeOffset local time value
```

Example of use:
```csharp
DateTime date = DateTime.Now.LocalTimeToUTCTime();
long dateMilliseconds = date.UTCDateTimeToUTCMillis();
_bc.ScriptService.ScheduleRunScriptMillisUTC("scriptName", Helpers.CreateJsonPair("testParm1", 1), dateMilliseconds, success, failure); // Pass it into one of our calls that needs UTC time.
```

---

For more information on brainCloud and its services, please check out [brainCloud Learn](https://docs.braincloudservers.com/learn/introduction/) and [API Reference](https://docs.braincloudservers.com/api/introduction).

### App Check tokens (C# / Unity)

Set your App Check token before authenticating. Refresh it before it expires, or pass `null` to clear it.
The SDK doesn't include Firebase; your app supplies the token.

```csharp
client.AuthenticationService.SetAppCheckToken(token);
```

To fetch a fresh token for each authentication, register a provider:

```csharp
client.AuthenticationService.SetAppCheckTokenProvider(completion =>
{
    // Fetch a token through your app's token service, then call:
    // completion(token, null);      // success
    // completion(null, errorText);  // failure
});
```

The provider takes priority over the stored token. 

Pass `null` to `SetAppCheckTokenProvider` to go back to using the stored token.

```csharp
client.AuthenticationService.SetAppCheckTokenProvider(null);
```

Configure these settings on the SDK thread. The provider can complete on any thread, but keep calling `RunCallbacks` or `Update` with `REST` or `ALL` processing enabled. If the provider fails or takes longer than 30 seconds, authentication fails with `ReasonCodes.CLIENT_APP_CHECK_TOKEN_ERROR`; it won't fall back to the stored token.
