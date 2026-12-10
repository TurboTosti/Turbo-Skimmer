# Third-party notices

Turbo Skimmer contains the files below. They are not covered by the licence of Turbo Skimmer.

`TurboSkimmer.Core` embeds two hyphenation pattern files as resources, so both files are inside `TurboSkimmer.exe`.
The files are unchanged copies from the hyph-utf8 package. Turbo Skimmer uses them to find the syllables of
English and Dutch words (R31, T27). `README.md` repeats the notices, because the release zip contains the README.

## Hyphenation patterns for American English (`hyph-en-us.tex`)

- File in this repository: `src/TurboSkimmer.Core/Bolding/Patterns/hyph-en-us.tex`
- Source URL: https://github.com/hyphenation/tex-hyphen/blob/CTAN-2024.12.31/hyph-utf8/tex/generic/hyph-utf8/patterns/tex/hyph-en-us.tex
- Package: hyph-utf8 (https://www.hyphenation.org/tex), git tag `CTAN-2024.12.31` of
  https://github.com/hyphenation/tex-hyphen. The file is the same at `master` (commit 5684c0f, 2026-02-24).
  Its last change is commit dce23b4 (2018-12-30). TeX Live and CTAN distribute the same file as
  `tex/generic/hyph-utf8/patterns/tex/hyph-en-us.tex`.
- Version: 2005-05-30 (legacy name `ushyphmax.tex`)
- Author: Gerard D.C. Kuiken
- SHA-256 (with LF line ends, as published): `f4ffcd96c5cbc886bdad23f95dcae8edc3cd3620eae62f7946eceda97c4e68f8`
- Hyphenation minimums (from the file): 2 letters before a break, 3 letters after a break.
- Licence: all-permissive. It allows copying and distribution in any medium, also inside a closed exe, if the
  copyright notice and the permission notice stay with the file. The embedded file keeps both unchanged.

Full licence text, as in the file:

```text
Copyright (C) 1990, 2004, 2005 Gerard D.C. Kuiken

Copying and distribution of this file, with or without modification,
are permitted in any medium without royalty provided the copyright
notice and this notice are preserved.
```

## Hyphenation patterns for Dutch (`hyph-nl.tex`)

- File in this repository: `src/TurboSkimmer.Core/Bolding/Patterns/hyph-nl.tex`
- Source URL: https://github.com/hyphenation/tex-hyphen/blob/CTAN-2024.12.31/hyph-utf8/tex/generic/hyph-utf8/patterns/tex/hyph-nl.tex
- Package: hyph-utf8 (https://www.hyphenation.org/tex), git tag `CTAN-2024.12.31` of
  https://github.com/hyphenation/tex-hyphen. The file is the same at `master` (commit 5684c0f, 2026-02-24).
  Its last change is commit ecf976a (2021-10-15). TeX Live and CTAN distribute the same file as
  `tex/generic/hyph-utf8/patterns/tex/hyph-nl.tex`.
- Version: 1.1 (November 1996; copyright changed March 2000; legacy name `nehyph96.tex`)
- Author: Piet Tutelaers
- SHA-256 (with LF line ends, as published): `d21499bfbee53e4d50e867ef92a41fd28b65725d7c91c980e4f8f02889bf6b2a`
- Hyphenation minimums (from the file): 2 letters before a break, 2 letters after a break.
- Licence: MIT (https://opensource.org/licenses/MIT). It allows use, copying and distribution, also inside a
  closed exe, if the copyright notice and the permission notice are included.

Full licence text:

```text
Copyright (C) 1996 Piet Tutelaers

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```
