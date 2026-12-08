cmake_minimum_required(VERSION 3.22)

project(GenshinAutoDialogue LANGUAGES CXX RC)

if(NOT WIN32 OR NOT MSVC OR NOT CMAKE_SIZEOF_VOID_P EQUAL 8)
    message(FATAL_ERROR "Use a 64-bit Visual Studio C++ toolchain for Windows.")
endif()

# Statically link the C++ runtime so the tray executable needs only Windows system DLLs.
set(CMAKE_MSVC_RUNTIME_LIBRARY "MultiThreaded$<$<CONFIG:Debug>:Debug>")

function(configure_win32_target target)
    target_compile_features(${target} PRIVATE cxx_std_17)
    target_compile_definitions(${target} PRIVATE UNICODE _UNICODE WIN32_LEAN_AND_MEAN NOMINMAX _WIN32_WINNT=0x0A00)
    target_compile_options(${target} PRIVATE "$<$<COMPILE_LANGUAGE:CXX>:/W4;/WX;/utf-8;/permissive->")
    target_include_directories(${target} PRIVATE native)
endfunction()

function(add_tray_app target)
    add_executable(${target} WIN32
        native/main.cpp
        native/run.cpp
        native/game.cpp
        native/settings.cpp
        native/settings.rc
    )
    configure_win32_target(${target})
    target_link_libraries(${target} PRIVATE user32 shell32 advapi32 comctl32 gdi32)
    target_link_options(${target} PRIVATE "/MANIFESTINPUT:${CMAKE_CURRENT_SOURCE_DIR}/native/app.manifest")
endfunction()

add_tray_app(GenshinDialogue)
set_target_properties(GenshinDialogue PROPERTIES OUTPUT_NAME GenshinAutoDialoge)
install(TARGETS GenshinDialogue RUNTIME DESTINATION .)
install(FILES LICENSE DESTINATION .)

include(CTest)
if(BUILD_TESTING)
    add_executable(DialogueTestReceiver WIN32 tests/native_transport.cpp native/game.cpp)
    configure_win32_target(DialogueTestReceiver)
    target_compile_definitions(DialogueTestReceiver PRIVATE GENSHIN_DIALOGUE_TEST_TARGET)
    target_link_libraries(DialogueTestReceiver PRIVATE user32)
    add_test(NAME background_transport COMMAND DialogueTestReceiver)
    set_tests_properties(background_transport PROPERTIES RUN_SERIAL TRUE TIMEOUT 30)

    add_tray_app(GenshinDialogueTest)
    target_compile_definitions(GenshinDialogueTest PRIVATE GENSHIN_DIALOGUE_TEST_TARGET)
    add_executable(TrayLifecycleTest tests/native_tray.cpp)
    configure_win32_target(TrayLifecycleTest)
    target_link_libraries(TrayLifecycleTest PRIVATE user32 advapi32)
    add_test(NAME tray_lifecycle COMMAND TrayLifecycleTest $<TARGET_FILE:GenshinDialogueTest> $<TARGET_FILE:DialogueTestReceiver>)
    set_tests_properties(tray_lifecycle PROPERTIES RUN_SERIAL TRUE TIMEOUT 35)

    add_executable(GenshinDialogueProbe tools/native_probe.cpp native/game.cpp)
    configure_win32_target(GenshinDialogueProbe)
    target_link_libraries(GenshinDialogueProbe PRIVATE user32)
endif()
