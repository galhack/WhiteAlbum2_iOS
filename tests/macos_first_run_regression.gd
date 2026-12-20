# SPDX-License-Identifier: Apache-2.0
# Run headless with a disposable wa2-test-* profile, WA2_TEST_FOLDER set to
# a working main game directory, and -- --resources <nonexistent directory>.
extends SceneTree

func _initialize() -> void:
    run.call_deferred()

func expect(ok: bool, reason: String) -> bool:
    if not ok:
        push_error("WA2_MAC_SETUP " + reason)
        quit(1)
    return ok

func run() -> void:
    var folder := OS.get_environment("WA2_TEST_FOLDER")
    if not expect(OS.get_name() == "macOS" and DisplayServer.get_name() == "headless" and
        OS.get_user_data_dir().get_file().begins_with("wa2-test-") and DirAccess.dir_exists_absolute(folder),
        "Use a headless disposable macOS profile and a main game folder"): return
    var scene = load("res://scene/Launcher.tscn").instantiate()
    root.add_child(scene)
    current_scene = scene
    await process_frame
    var setup: Control = scene.get_node("FirstLaunch")
    var home: Control = scene.get_node("Home")
    var choose: Button = setup.get_node("ChooseFolder")
    var message: Label = setup.get_node("FolderMessage")
    var initial := message.text
    if not expect(setup.visible and not home.visible and choose.has_focus(), "Missing folder should prompt immediately"): return
    var old := FileAccess.get_sha256("user://launcher.cfg") if FileAccess.file_exists("user://launcher.cfg") else ""
    for path in ["", OS.get_user_data_dir(), folder]:
        choose.pressed.emit()
        var picker: FileDialog = scene.get_node("GameFolderPicker")
        if not expect(picker.file_mode == FileDialog.FILE_MODE_OPEN_DIR and picker.use_native_dialog, "Choose directories only"): return
        picker.hide()
        if path.is_empty(): picker.canceled.emit()
        else: picker.dir_selected.emit(path)
        await process_frame
        if path == folder: break
        if not expect(setup.visible and not home.visible and not message.text.is_empty(), "Setup must allow retry"): return
        if not expect(path.is_empty() or initial != message.text, "Missing files should be reported"): return
        var saved := FileAccess.get_sha256("user://launcher.cfg") if FileAccess.file_exists("user://launcher.cfg") else ""
        if not expect(saved == old, "Invalid selection must not replace the saved path"): return
    if not expect(not setup.visible and home.visible and home.get_node("Play").has_focus(), "Return to Play on success"): return
    var config := ConfigFile.new()
    if not expect(config.load("user://launcher.cfg") == OK and config.get_value("game", "directory") == folder,
        "Remember the directory before the first game starts"): return
    var patch := FileAccess.file_exists(folder.path_join("ck-gal.pak")) and FileAccess.file_exists(folder.path_join("fon.pak"))
    if not expect(config.get_value("game", "language") == ("zh-Hans" if patch else "ja"), "Detect installed language"): return
    print("WA2_MAC_SETUP_OK first launch, cancel, retry, persistence, language and focus")
    scene.queue_free()
    await process_frame
    quit(0)
