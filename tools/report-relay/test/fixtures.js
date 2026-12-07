// A crash and a wrong detection as JoyPro sends them (schema 1).
export function crash(overrides = {}) {
  return {
    schema: 1,
    kind: "crash",
    appVersion: "2.7.7",
    os: "Windows 11 Pro 10.0.26100 x64",
    dotnet: "9.0.4",
    created: "2026-12-05T10:00:00Z",
    context: "UI thread",
    exception: {
      type: "System.NullReferenceException",
      message: "Object reference not set to an instance of an object.",
      frames: [
        "at JoyPro.Gui.ViewModels.MainWindowViewModel.LoadDeviceCardsAsync() in D:\\a\\src\\MainWindowViewModel.DeviceCenter.cs:line 140",
        "at System.Threading.Tasks.Task.Run()",
      ],
    },
    devices: [{ name: "WINWING Orion Throttle", vidPid: "4098:BE62", model: "winwing-orion2-throttle" }],
    files: ["%USERPROFILE%\\Saved Games\\DCS\\Config\\Input\\FA-18C_hornet\\joystick\\x.diff.lua"],
    ...overrides,
  };
}

export function wrongDevice(overrides = {}) {
  return {
    schema: 1,
    kind: "wrong-detection",
    appVersion: "2.7.7",
    device: {
      vidPid: "4098:BEF1",
      hidName: "Rudder Pedals",
      axes: 3,
      buttons: 0,
      hats: 0,
      axisNames: ["JOY_X", "JOY_Y", "JOY_Z"],
      guessedId: "thrustmaster-tfrp",
      guessedName: "Thrustmaster TFRP",
      pickedId: "winwing-orion-metal-rudder-pedals",
      pickedName: "WINWING Orion Metal Rudder Pedals",
      where: "layout",
    },
    ...overrides,
  };
}
