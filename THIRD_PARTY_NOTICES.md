# Third-party notices

keeb is MIT-licensed (see LICENSE). It bundles the data sets below, which are separate files under `src/Keeb.Core/Dict/` and `src/Keeb.Core/Composers/`, each under its own license. `tools/build-dicts.cs` rebuilds them from the upstream URLs; `src/Keeb.Core/Dict/SOURCES.md` lists the trim steps.

GPL/LGPL data (for example SKK-JISYO, rime tables and the GPL AOSP word lists) is **not** bundled. The app can import those files at runtime: `ConversionDictionary.ParseSkk`, `Dictionary.ParseAospCombined`.

| Data | Files | Source | License |
| --- | --- | --- | --- |
| FrequencyWords (OpenSubtitles 2018), © Hermit Dave | `Dict/{en,el,ka,hy,hi,ta,te,ml,ms,sr,ur}.txt.gz` | https://github.com/hermitdave/FrequencyWords | CC BY-SA 4.0 (content); the derived lists are CC BY-SA 4.0 too |
| aosp-dictionaries experimental word lists, built by Helium314 from the Leipzig Corpora Collection | `Dict/{ar,bg,cs,da,de,es,fa,fi,fr,hu,id,it,nb,nl,pl,pt,ro,ru,sv,tl,tr,uk,vi}.txt.gz` | https://codeberg.org/Helium314/aosp-dictionaries (`wordlists_experimental/`), https://wortschatz.uni-leipzig.de/en/download/ | CC BY 4.0 |
| Leipzig Corpora Collection, English news 2023 (1M sentences): word-pair counts only | `Dict/en.next.gz` | https://wortschatz.uni-leipzig.de/en/download/ (`eng_news_2023_1M`) | CC BY 4.0 |
| aosp-dictionaries Hebrew experimental list | `Dict/he.txt.gz` | same repo, `wordlists_experimental/main_he.combined` | CC BY-SA 4.0 |
| aosp-dictionaries Bangla list | `Dict/bn.txt.gz` | same repo, `wordlists/main_bn.combined` | CC BY 4.0 |
| PyThaiNLP Thai word list (via aosp-dictionaries) | `Dict/th.txt.gz` | https://github.com/PyThaiNLP/pythainlp (`wordlists/main_th.combined`) | CC0 1.0 |
| Mozc OSS dictionary (IPAdic-based, plus the Okinawa dictionary) | `Dict/ja.conv.gz` | https://github.com/google/mozc/tree/master/src/data/dictionary_oss | BSD 3-Clause + IPAdic/ICOT notice + public domain (notices below) |
| CC-CEDICT, published by MDBG | `Dict/zh-pinyin.conv.gz` (with the FrequencyWords `zh_cn` list for ranking) | https://www.mdbg.net/chinese/dictionary?page=cc-cedict | CC BY-SA 4.0 |
| Unicode emoji-test.txt 15.1 | `Dict/emoji.txt.gz` (derived) | https://www.unicode.org/Public/emoji/15.1/emoji-test.txt | Unicode License v3 (notice below) |
| Unicode Unihan database (kCangjie, kHanyuPinlu, kMandarin) | `Dict/zh-cangjie.conv.gz`, `Composers/zhuyin-pinyin.json` (derived), ranking of `zh-pinyin` | https://www.unicode.org/Public/UCD/latest/ucd/Unihan.zip | Unicode License v3 (notice below) |

| IBM Model M photo (cutout), by Raymangold22; maker's badge painted out | app icon, `src/Keeb.App/Platforms/Android/Resources/mipmap-*`, `store/` (via `tools/make-icons.py`) | https://commons.wikimedia.org/wiki/File:IBM_Model_M.png | CC0 1.0 |
| "Red Pencil" photo, by Michał Grosicki | same | https://stocksnap.io/photo/red-pencil-8JXSGMMM5U | CC0 1.0 |
| Material Symbols Rounded icons, © Google | path data in `src/Keeb.Render/Icons.cs` (keyboard keys and app UI) | https://github.com/google/material-design-icons | Apache License 2.0 |

The composer tables `compose`, `morse`, `itrans-hi`, `latin-ru`, `romaji-*`, `vi-*` and `sera-am` were written for keeb and are MIT.

## Attribution for the CC BY / CC BY-SA data

- FrequencyWords by Hermit Dave, https://github.com/hermitdave/FrequencyWords, CC BY-SA 4.0 (https://creativecommons.org/licenses/by-sa/4.0/). keeb trimmed and filtered it; see SOURCES.md.
- Word lists from Helium314/aosp-dictionaries (https://codeberg.org/Helium314/aosp-dictionaries), built from the Leipzig Corpora Collection (D. Goldhahn, T. Eckart & U. Quasthoff: *Building Large Monolingual Dictionaries at the Leipzig Corpora Collection: From 100 to 200 Languages*, LREC 2012), CC BY 4.0 (https://creativecommons.org/licenses/by/4.0/). The Hebrew list is CC BY-SA 4.0. keeb converted them to `word<TAB>frequency` and trimmed them to the top 20,000 words.
- English next-word pairs counted by keeb from the Leipzig Corpora Collection's `eng_news_2023_1M` corpus (D. Goldhahn, T. Eckart & U. Quasthoff, LREC 2012), CC BY 4.0 (https://creativecommons.org/licenses/by/4.0/). keeb kept only how often one listed word follows another (the 6 most frequent followers of each of the 5,000 most frequent words, seen at least 3 times); no text from the corpus is included.
- CC-CEDICT, Community maintained free Chinese-English dictionary, published by MDBG, CC BY-SA 4.0. Referenced work: CEDICT, Copyright (C) 1997, 1998 Paul Andrew Denisowski. keeb kept the simplified form and the toneless pinyin and dropped the glosses.

## Mozc (google/mozc LICENSE, verbatim)

```
Copyright 2010-2018, Google Inc.
All rights reserved.

Redistribution and use in source and binary forms, with or without
modification, are permitted provided that the following conditions are
met:

  * Redistributions of source code must retain the above copyright
    notice, this list of conditions and the following disclaimer.
  * Redistributions in binary form must reproduce the above
    copyright notice, this list of conditions and the following disclaimer
    in the documentation and/or other materials provided with the
    distribution.
  * Neither the name of Google Inc. nor the names of its
    contributors may be used to endorse or promote products derived from
    this software without specific prior written permission.

THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS
"AS IS" AND ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT
LIMITED TO, THE IMPLIED WARRANTIES OF MERCHANTABILITY AND FITNESS FOR
A PARTICULAR PURPOSE ARE DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT
OWNER OR CONTRIBUTORS BE LIABLE FOR ANY DIRECT, INDIRECT, INCIDENTAL,
SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES (INCLUDING, BUT NOT
LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES; LOSS OF USE,
DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND ON ANY
THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT
(INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE
OF THIS SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.

---

Files: src/data/dictionary*

Copyright 2000, 2001, 2002, 2003 Nara Institute of Science
and Technology.  All Rights Reserved.

Use, reproduction, and distribution of this software is permitted.
Any copy of this software, whether in its original form or modified,
must include both the above copyright notice and the following
paragraphs.

Nara Institute of Science and Technology (NAIST),
the copyright holders, disclaims all warranties with regard to this
software, including all implied warranties of merchantability and
fitness, in no event shall NAIST be liable for
any special, indirect or consequential damages or any damages
whatsoever resulting from loss of use, data or profits, whether in an
action of contract, negligence or other tortuous action, arising out
of or in connection with the use or performance of this software.

A large portion of the dictionary entries
originate from ICOT Free Software.  The following conditions for ICOT
Free Software applies to the current dictionary as well.

Each User may also freely distribute the Program, whether in its
original form or modified, to any third party or parties, PROVIDED
that the provisions of Section 3 ("NO WARRANTY") will ALWAYS appear
on, or be attached to, the Program, which is distributed substantially
in the same form as set out herein and that such intended
distribution, if actually made, will neither violate or otherwise
contravene any of the laws and regulations of the countries having
jurisdiction over the User or the intended distribution itself.

NO WARRANTY

The program was produced on an experimental basis in the course of the
research and development conducted during the project and is provided
to users as so produced on an experimental basis.  Accordingly, the
program is provided without any warranty whatsoever, whether express,
implied, statutory or otherwise.  The term "warranty" used herein
includes, but is not limited to, any warranty of the quality,
performance, merchantability and fitness for a particular purpose of
the program and the nonexistence of any infringement or violation of
any right of any third party.

Each user of the program will agree and understand, and be deemed to
have agreed and understood, that there is no warranty whatsoever for
the program and, accordingly, the entire risk arising from or
otherwise connected with the program is assumed by the user.

Therefore, neither ICOT, the copyright holder, or any other
organization that participated in or was otherwise related to the
development of the program and their respective officials, directors,
officers and other employees shall be held liable for any and all
damages, including, without limitation, general, special, incidental
and consequential damages, arising out of or otherwise in connection
with the use or inability to use the program or any product, material
or result produced or otherwise obtained by using the program,
regardless of whether they have been advised of, or otherwise had
knowledge of, the possibility of such damages at any time during the
project or thereafter.  Each user will be deemed to have agreed to the
foregoing by his or her commencement of use of the program.  The term
"use" as used herein includes, but is not limited to, the use,
modification, copying and distribution of the program and the
production of secondary products from the program.

In the case where the program, whether in its original form or
modified, was distributed or delivered to or received by a user from
any person, organization or entity other than ICOT, unless it makes or
grants independently of ICOT any specific warranty to the user in
writing, such person, organization or entity, will also be exempted
from and not be held liable to the user for any such damages as noted
above as far as the program is concerned.

---

Files: src/data/dictionary*

Public Domain Dataです。使用・変更・配布に関しては一切の制限をつけません。
商品などに組み込むことも自由に行なってください。すでにいくつかの辞書には沖縄辞書が採用されています。
勝手ながら、沖縄辞書に寄贈された辞書も in the Public Domain' 扱いとさせていただきます。
```

## Okinawa dictionary (from mozc src/data/dictionary_oss/README.txt, verbatim)

```
Okinawa dictionary is licensed as follows

Public Domain Dataです。使用・変更・配布に関しては一切の制限をつけません。
商品などに組み込むことも自由に行なってください。すでにいくつかの辞書には沖縄辞書が採用されています。
勝手ながら、沖縄辞書に寄贈された辞書も in the Public Domain' 扱いとさせていただきます。

```

## Unicode License v3 (Unihan and emoji-test.txt, verbatim)

```
UNICODE LICENSE V3

COPYRIGHT AND PERMISSION NOTICE

Copyright © 1991-2026 Unicode, Inc.

NOTICE TO USER: Carefully read the following legal agreement. BY
DOWNLOADING, INSTALLING, COPYING OR OTHERWISE USING DATA FILES, AND/OR
SOFTWARE, YOU UNEQUIVOCALLY ACCEPT, AND AGREE TO BE BOUND BY, ALL OF THE
TERMS AND CONDITIONS OF THIS AGREEMENT. IF YOU DO NOT AGREE, DO NOT
DOWNLOAD, INSTALL, COPY, DISTRIBUTE OR USE THE DATA FILES OR SOFTWARE.

Permission is hereby granted, free of charge, to any person obtaining a
copy of data files and any associated documentation (the "Data Files") or
software and any associated documentation (the "Software") to deal in the
Data Files or Software without restriction, including without limitation
the rights to use, copy, modify, merge, publish, distribute, and/or sell
copies of the Data Files or Software, and to permit persons to whom the
Data Files or Software are furnished to do so, provided that either (a)
this copyright and permission notice appear with all copies of the Data
Files or Software, or (b) this copyright and permission notice appear in
associated Documentation.

THE DATA FILES AND SOFTWARE ARE PROVIDED "AS IS", WITHOUT WARRANTY OF ANY
KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF
MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT OF
THIRD PARTY RIGHTS.

IN NO EVENT SHALL THE COPYRIGHT HOLDER OR HOLDERS INCLUDED IN THIS NOTICE
BE LIABLE FOR ANY CLAIM, OR ANY SPECIAL INDIRECT OR CONSEQUENTIAL DAMAGES,
OR ANY DAMAGES WHATSOEVER RESULTING FROM LOSS OF USE, DATA OR PROFITS,
WHETHER IN AN ACTION OF CONTRACT, NEGLIGENCE OR OTHER TORTIOUS ACTION,
ARISING OUT OF OR IN CONNECTION WITH THE USE OR PERFORMANCE OF THE DATA
FILES OR SOFTWARE.

Except as contained in this notice, the name of a copyright holder shall
not be used in advertising or otherwise to promote the sale, use or other
dealings in these Data Files or Software without prior written
authorization of the copyright holder.
```
