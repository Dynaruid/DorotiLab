val output = gradle.startParameter.projectProperties.getValue("netAndroidBuildDirOverride")
gradle.beforeProject {
    if (path != ":") layout.buildDirectory.set(file(output))
}
