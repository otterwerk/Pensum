using InstallKit;

// One definition for every system. Windows gets the MSI, Linux gets .deb, .rpm, AppImage and Flatpak.
// The plan is in each user's own folder, so neither an update nor uninstalling touches it.
return InstallerHost.Run(args, plan =>
    plan.App(AppBuilder.Create("Pensum")
        .WithPublisher("Otterwerk", "madebyotters@gmail.com")
        .WithDescription("A calm planner that never puts more on your day than fits.")
        .WithAppId("io.github.otterwerk.Pensum") // never change this: Flatpak would see another app
        .WithMainExecutable("Pensum")
        .WithIcon("icon.png")
        .Content(c => c.Payload("Pensum"))
        .Windows(w => w
            .WithUpgradeCode("9d2b85f1-a2fb-4236-bbfd-ec0ddfb57121") // never change this
            // Windows would look for programs that hold the exe and end them itself. RunningApp has closed it by then.
            .Settings(s => s.Property("MSIRESTARTMANAGERCONTROL", "Disable"))
            .Appearance(a => a.Modern().AccentColor("#6F5DAB"))
            .Lifecycle(l => l
                // Every change is saved at once, so ending it is safe.
                .OnLoad(RunningApp.Close)
                .CloseApplication("Pensum.exe", true, 3)
                // As the user who installs it, not as administrator.
                .RunAfterInstall("Pensum.exe", "--installed", c => { c.Elevated = false; c.CheckExitCode = false; })
                // Takes the start with the computer away again.
                .RunBeforeUninstall("Pensum.exe", "--uninstall", c => { c.Elevated = false; c.CheckExitCode = false; })))
        .Linux(l => l
            .WithCategory("Office")
            // The sandbox of a Flatpak allows nothing but a window. Azure DevOps needs the network,
            // and the token is kept in the keyring of the desktop.
            .WithFlatpakPermission("--share=network")
            .WithFlatpakPermission("--talk-name=org.freedesktop.secrets")
            // Where Feierabend says that you are clocked in, and the entry that starts Pensum with the desktop.
            .WithFlatpakPermission("--filesystem=xdg-run/otterwerk:create")
            .WithFlatpakPermission("--filesystem=xdg-config/autostart:create"))));
