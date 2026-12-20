# Twincheck for Windows 11

Twincheck compares local files without deleting, moving, renaming or overwriting them. It requires Windows 11 with .NET Framework 4.8 or newer. No installer, account, network service or administrator rights are required. The executable is unsigned.

## Find duplicates

1. Open Twincheck.exe and choose **Add folders**, or drag one or more folders or drives into the window. To select multiple folders in the same location, hold Ctrl in the picker. You can also drop folders onto the executable.
2. Leave **Same name + exact content** selected to keep differently named screenshots separate. Set the minimum size to **0 Bytes** to include even empty files. To find large copies faster, try **100 MB** first. Sizes use powers of 1,024.
3. Pick **Start scan**. Twincheck looks within and across all selected folders. A whole drive can take a while. Press Escape to cancel.
4. Select a group to see its files, paths, sizes and local modification times. Each row shows the complete path, including the filename, below its bold title. Long paths wrap as the window changes size. Drag the divider above the file list up to give the paths more room. Choose **Open all folders** below the list to reveal every match in the current group. Twincheck opens each folder once and selects matching files together. The number on the button counts distinct folders. If more than ten folders would open, Twincheck asks first. Choose **Stop opening** to stop opening additional folders. Double-click a file or select its own folder icon to reveal it individually. Select multiple locations with Ctrl or Shift, then press Ctrl+C to copy paths.
5. Use Ctrl+F to filter groups by any part of a name, folder path or checksum. Matching groups show all their members. Use **Export CSV** to save just the visible groups, or clear your search first for the whole report. Choose a new filename. Report paths can contain private information.
6. Check the skipped entry count in the bottom bar. Select it to see reasons or export a separate report. An inaccessible directory can account for many files.

## Interpreting matches

- **Same name + exact content** is the default. It requires identical names, capitalization, extensions and lengths before checking SHA-256 and comparing all bytes. The folders may differ. For example, Role3-100.bmp and Role3-101.bmp will stay separate even if they captured the same image.
- **Exact content (any name)** first groups files by length. Only candidates are read for SHA-256. When checksums match, Twincheck compares every byte with a representative of the group. File names and modified dates can differ. Empty files all have the same contents and save no space.
- **File name + size**, **File name** and **File size** find possible matches using properties only. Names include extensions and ignore capitalization. Size compares the exact byte count. These modes don't establish identical contents.
- **Potential savings** counts the logical bytes of all extra verified copies, keeping one per group. The total at the top covers the full scan. The CSV counts each group's extra bytes once. Actual space freed depends on allocation, compression, hard links, and other filesystem details.
- Verification concerns the standard file contents. Alternate data streams, file permissions, ownership and other metadata can differ. Visual similarity is outside the scope of this tool. A resized photo or re-encoded video is a different file.
- Matching files may be necessary for separate projects, backups, installed software or virtual machines. Review dependencies and backups before making changes elsewhere. Deleting a synced file in Explorer may delete its cloud copy too. Scan again if anything changes.
- Scanning skips offline and recall-marked files and folders, junctions, symbolic links, unsupported reparse points, and unreadable or locked candidates. Follow the skipped list for details. Folders and files you filtered out are not errors. A locally available folder may have cloud-only children. Scan local folders to avoid relying on network or sync behavior.
- The scanner checks file identity using the volume serial number and file ID for matching candidates to avoid counting aliases twice. Identity support varies by filesystem. Scans are not snapshots, so close programs that are actively writing the files you want to compare.
- The CSV uses UTF-8 with a byte-order mark. Text starting with a spreadsheet formula character receives a leading apostrophe for spreadsheet safety. Modification times in CSV use UTC. Ctrl+C in the lower pane copies the original paths.

## Build from source

Extract this ZIP into an empty folder on Windows 11. In PowerShell, run the following from that folder using the normal script policy for your computer.

    .\build.ps1

This uses the .NET Framework C# compiler and WPF assemblies included with Windows. The build writes Twincheck.exe into the source folder. Twincheck.ico is included. Icon.cs contains its drawing code. No package downloads are needed.

To build and run the checks against generated sample data, use the following command.

    .\build.ps1 -Test -UiTest

The UI checks create a uniquely named ui-check folder with preview screenshots. The test suite reports when Windows does not allow creation of a physical hard link. An alternate-path identity test also runs on standard case-insensitive Windows folders.
