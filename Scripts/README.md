# README for Build Scripts

> [!NOTE]
> Before running any scripts in this folder, please close Visual Studio.

## Build the client

Double-click the following script file: `Build.bat`.

## Publish signed War of Dawn updates

Create a signed full release from the distribution folder with:

```powershell
.\Scripts\Publish-WoDUpdates.ps1 -ModPath "E:\CnC：War of Dawn vR1.0.3" -OutputPath "E:\WoD发布\new-release" -FullRelease -IncludeMusic -UpdaterVersion "WoD-R1.0.3"
```

Use a new output directory each time. The script excludes player settings, saves,
logs, replay data, and debug symbols. Music remains an optional component.
It generates SHA-256 file hashes and RSA signatures using the publisher's
DPAPI-protected key.

The R1.0.3 distribution uses `https://1.13.193.56/releases/R1.0.3/`.
Later patches for this installation generation must retain updater generation
`WoD-R1.0.3` and use the same channel. On the server, publish the staged archive
with `publish_updates.py ARCHIVE --channel releases/R1.0.3`.
The publisher verifies signatures and all file hashes before activating the
candidate directory atomically.

The original server root serves a signed manual-install notice generated with
`-ManualOnly -UpdaterVersion "WoD-R1.0.3"`. Its file list is empty, and the
updater generation differs from older installations. Older clients are directed
to the full download URL instead of applying the new baseline automatically.
The signed `version`, `version.sig`, and update scripts should also be copied
back into the distribution folder before distributing that folder.

## Update the common assembly list

You should do this if you have introduced any new NuGet dependencies.

1. Launch Powershell (`pwsh`, not `PowerShell`) and switch to this folder. 

2. `.\Build.ps1 -NoMove`

3. `.\Get-CommonAssemblyList.ps1 -Net8 > ..\CommonAssemblies.txt`

4. `.\Get-CommonAssemblyList.ps1 > ..\CommonAssembliesNetFx.txt`

5. Carefully check the changes with Git diff:
- If you have introduce new NuGet dependencies, check if they have appeared in the list.
    - If they do show in the list, it's expected.
    - If they do not show there, **do not** manually add them to the list. Think carefully about whether these libraries should differ among DX/GL/XNA builds.
- If there are other libraries get **removed** from this list, don't just commit the changes. Does this library exist in the `Compiled` folder?
    - If so, we can **resume** this line instead of removing it. 
    - If not, think carefully if we should keep this item, depending on whether these libraries should differ among DX/GL/XNA builds.
        - Specifically, we intend to leave `ClientUpdater.dll` and `ClientUpdater.pdb` files in that list since we *know* this library does not differ among DX/GL/XNA builds, regardless the fact that these two files are different among DX/GL/XNA builds.
- If there are other libraries just get **added** in this list, check if such a library has already been shown up in **previous** releases of the client.
    - If so, we should **delete** such a line, because a library showing in this list has a lower priority than the library that is not included in this list.
    - If not, we can keep the changes. This means a commit after the latest release brought another dependency and **forgot** to update the common assembly list. It's lucky we catch it up before making a new release. Note: if this dependency change is unrelated with your current PR, don't mix it up in the current PR, but rather, use a separate PR to update the forgotten dependency in the common assembly list.

6. Delete the `Compiled` folder since it is produced with `-NoMove` parameter. We should absolutely **not** distribute these files.
