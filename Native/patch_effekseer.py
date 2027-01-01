# Run by build_effekseer.bat: gives Effekseer's objects memory that starts out as zeros. Running it again changes nothing.
import pathlib
import sys

path = pathlib.Path(sys.argv[1]) / "Dev/Cpp/Effekseer/Effekseer/SIMD/Utils.h"
text = path.read_bytes().decode("utf-8")
before, after = "return _mm_malloc(size, align);", "return memset(_mm_malloc(size, align), 0, size);"
if after not in text:
    if text.count(before) != 1 or text.count("#pragma once") + text.count("#define") == 0:
        sys.exit(f"{path} isn't as expected, so its memory can't be zeroed.")
    first = text.index("#include")
    text = text[:first] + "#include <string.h>\n" + text[first:].replace(before, after)
    path.write_bytes(text.encode("utf-8"))
