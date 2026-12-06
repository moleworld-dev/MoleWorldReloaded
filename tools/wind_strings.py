"""Write string tables consumed by WindEngine's localization compiler."""


def write_strings(destination, strings):
    contents = "".join(f"[{key}]\n{value}\n" for key, value in strings.items())
    destination.write_text(contents, encoding="utf-8", newline="\n")
