"""Build the offline, per-user MSI from the verified self-contained Windows publish.
Requires WiX 4.0.6. Does not depend on the Inno executable or any download at setup time.
"""
import argparse
import hashlib
from pathlib import Path
import re
import subprocess
import uuid
import tempfile
import shutil
from xml.etree import ElementTree as ET

parser = argparse.ArgumentParser()
parser.add_argument("app", type=Path)
parser.add_argument("output", type=Path)
parser.add_argument("version")
parser.add_argument("wix")
parser.add_argument("--proof", action="store_true", help="Separate product, separate target, no desktop changes")
args = parser.parse_args()
app = args.app.resolve()
out = args.output.resolve()
if not re.fullmatch(r"3\.5\.\d+", args.version) or not (app / "Skydive.exe").is_file():
    raise ValueError("Expected the Skydive 3.5 publish directory")
if out.exists():
    raise FileExistsError(out)
if not subprocess.check_output([args.wix, "--version"], text=True).strip().startswith("4.0.6+"):
    raise ValueError("Pin wix 4.0.6")
out.parent.mkdir(parents=True,exist_ok=True)
# FCI in the native cabinet builder fails on some non-ANSI staging paths.
stage = tempfile.TemporaryDirectory(prefix="sky-msi-")
rootdir = Path(stage.name)
(rootdir / "obj").mkdir()
work = rootdir / "payload"
shutil.copytree(app, work)
shutil.copy2(Path(__file__).resolve().parents[1] / "installer" / "guide.txt", work / "guide.txt")
app = work
root = ET.Element("Wix", xmlns="http://wixtoolset.org/schemas/v4/wxs")
add = ET.SubElement
upgrade = uuid.UUID("cc6d729d-20bb-4aeb-8e70-23c1626275cc" if not args.proof else "953146ae-b347-401f-bce9-ba5af212f628")
package = add(root, "Package", Name="Skydive Local" + (" QA" if args.proof else ""), Manufacturer="Skydive Local",
              Language="1049", Codepage="1251", UpgradeCode=str(upgrade), Version=args.version,
              InstallerVersion="500", Compressed="yes", Scope="perUser")
add(package, "MajorUpgrade", DowngradeErrorMessage="Уже установлена более новая версия Sky.")
add(package, "MediaTemplate", EmbedCab="yes", CompressionLevel="mszip")
build = add(package, "Property", Id="SKYOSBUILD", Secure="yes")
add(build, "RegistrySearch", Id="SkyBuild", Root="HKLM", Key=r"SOFTWARE\Microsoft\Windows NT\CurrentVersion",
    Name="CurrentBuildNumber", Type="raw", Bitness="always64")
add(package, "Launch", Condition="Installed OR (VersionNT64 AND SKYOSBUILD >= 19041)",
    Message="Нужна 64-разрядная Windows 10 версии 2004 или новее.")
add(package, "Property", Id="MsiLogging", Value="iwearmo")
add(package, "Property", Id="ARPPRODUCTICON", Value="SkyIcon")
add(package, "Icon", Id="SkyIcon", SourceFile=str(app / "Skydive.exe"))
feature = add(package, "Feature", Id="Sky", Title="Skydive", Level="1")
local = add(package, "StandardDirectory", Id="LocalAppDataFolder")
base = add(local, "Directory", Id="SkyBase", Name="SkydiveLocal")
main = add(base, "Directory", Id="INSTALLFOLDER", Name="Sky MSI" if not args.proof else "Sky Проверка MSI")
directories = {Path(): main}
components = {}

def identifier(name):
    return "a" + hashlib.sha256(name.encode("utf-8")).hexdigest()[:26]

def folder(path):
    if path not in directories:
        directories[path] = add(folder(path.parent), "Directory", Id=identifier("dir:" + str(path)), Name=path.name)
    return directories[path]

def component(path):
    if path not in components:
        rel = path.as_posix().lower()
        cid = identifier("group:" + rel)
        node = add(folder(path), "Component", Id=cid, Guid=str(uuid.uuid5(upgrade, rel)), Bitness="always64")
        add(node, "RegistryValue", Root="HKCU", Key=r"Software\Skydive\MSI" + ("_QA" if args.proof else ""),
            Name=cid, Value=args.version, Type="string", KeyPath="yes")
        add(node, "RemoveFolder", Id="remove_" + cid, On="uninstall")
        add(feature, "ComponentRef", Id=cid)
        components[path] = node
    return components[path]

# MSI and Inno never share a payload tree. Uninstall never removes the user's settings.
files = {p.relative_to(app): p for p in app.rglob("*") if p.is_file() and p.suffix != ".pdb" and p.name != "trial.flag"}
for path, src in sorted(files.items(), key=lambda x: x[0].as_posix().casefold()):
    fid = "SkyExe" if path == Path("Skydive.exe") else identifier("file:" + path.as_posix())
    add(component(path.parent), "File", Id=fid, Source=str(src), Name=path.name, KeyPath="no")
if not args.proof:
    add(package, "StandardDirectory", Id="DesktopFolder")
    add(package, "StandardDirectory", Id="ProgramMenuFolder")
    for sid, directory, title, arg in [("SkyDesktop", "DesktopFolder", "Sky", ""),
                                       ("SkyStart", "ProgramMenuFolder", "Sky", ""),
                                       ("SkyModels", "ProgramMenuFolder", "Sky — локальная модель", "--prepare-models"),
                     ("SkySafe", "ProgramMenuFolder", "Sky — диагностика", "--safe")]:
        attrs = dict(Id=sid, Directory=directory, Name=title, Target="[#SkyExe]", WorkingDirectory="INSTALLFOLDER",
                     Icon="SkyIcon", IconIndex="0")
        if arg:
            attrs["Arguments"] = arg
        add(component(Path()), "Shortcut", **attrs)

# Native Windows Installer UI: no nested installer, script, network or custom executable actions.
ui = add(package, "UI")
add(ui, "TextStyle", Id="Normal", FaceName="Segoe UI", Size="9")
add(ui, "TextStyle", Id="Heading", FaceName="Segoe UI", Size="15", Bold="yes")
add(package, "Property", Id="DefaultUIFont", Value="Normal")
seq = add(package, "InstallUISequence")
def dialog(ident, title, text, label, cancel=False):
    d = add(ui, "Dialog", Id=ident, Width="346", Height="175", Title="Установка Sky [ProductVersion]")
    add(d, "Control", Id="Heading", Type="Text", X="15", Y="16", Width="315", Height="27", Transparent="yes", Text="{\\Heading}" + title)
    add(d, "Control", Id="Info", Type="Text", X="15", Y="55", Width="315", Height="64", Text=text)
    add(d, "Control", Id="Rule", Type="Line", X="0", Y="131", Width="346", Height="0")
    ok = add(d, "Control", Id="Continue", Type="PushButton", X="225", Y="140", Width="105", Height="23",
             Default="yes", Cancel="no" if cancel else "yes", Text=label)
    add(ok, "Publish", Event="EndDialog", Value="Return")
    if cancel:
        other = add(d, "Control", Id="Stop", Type="PushButton", X="135", Y="140", Width="82", Height="23", Cancel="yes", Text="Отмена")
        add(other, "Publish", Event="EndDialog", Value="Exit")
dialog("WelcomeSky", "Установить Sky", "Sky будет доступен в твоём профиле Windows. Голосовые модели входят в комплект. Закрой предыдущую версию Sky перед обновлением.", "Установить", True)
dialog("ReadySky", "Sky установлен", "Открой ярлык Sky на рабочем столе. Если окно не появилось, в меню «Пуск» выбери «Sky — диагностика».", "Готово")
add(seq, "Show", Dialog="WelcomeSky", Before="ExecuteAction", Condition="NOT Installed AND NOT REMOVE")
add(seq, "Show", Dialog="ReadySky", OnExit="success", Condition="NOT REMOVE")
source = rootdir / "Skydive.wxs"
ET.indent(root)
ET.ElementTree(root).write(source, encoding="utf-8", xml_declaration=True)
subprocess.run([str(Path(args.wix).resolve()), "build", "-arch", "x64", "-intermediateFolder", str(rootdir / "obj"),
                "-pdbtype", "none", "-o", str(rootdir / "Sky.msi"), str(source)], check=True, cwd=rootdir)
shutil.copyfile(rootdir / "Sky.msi", out)
stage.cleanup()
print(f"MSI includes {len(files)} files in {len(components)} components")
