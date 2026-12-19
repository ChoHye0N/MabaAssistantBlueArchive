# OCR accuracy (Korean client)

Measured 2026-11-04 with `tools/measure_ocr.py`: RapidOCR 3.10.0, PP-OCRv5 mobile Korean model, with detection on as in the task runner. Every expected value was reviewed by eye against the crop. Labels are local (`assets-local/ocr-labels/ko.json`), because they point at screenshots.

## What follows from it
- **Numbers are read with a 16 px margin around the crop** (`read_number`). Text detection fails on tight crops; a failed read is empty, not wrong. On native 1920x1080 crops without the margin credits read `105,521,1,567`: the number was split.
- **Names are read without a margin**: with it they read worse. One character of a name can be wrong from one screen to the next (`샬레 업무관` as `살레업무관`), so fixed lists of names are matched with `fuzzy` (one misread character).
- **No icon in a region.** The first pyroxene region included the edge of the crystal: half of the reads were empty. Moved 10 px right, all were read.

## Results
Saved 1280x720 screenshots, unique crops, the regions the tasks use, no margin.

| Kind | Items | Exact | Exact % | Mean score |
|---|---|---|---|---|
| AP (`120/240`) | 60 | 60 | 100.0 | 0.999 |
| Credits | 58 | 58 | 100.0 | 0.975 |
| Pyroxene | 58 | 58 | 100.0 | 0.999 |
| Pyroxene, region before the fix | 58 | 29 | 50.0 | 0.981 |
| Tickets (`7/7`) | 4 | 4 | 100.0 | 0.904 |
| Stage numbers | 28 | 28 | 100.0 | 0.997 |
| Student names (invite list) | 15 | 15 | 100.0 | 0.988 |
| Schedule locations | 40 | 34 | 85.0 | 0.952 |

Total without the old pyroxene region: 257 of 263 (97.7%). Digits: 208 of 208; none was misread. Time per crop: about 1 to 2 s on CPU.

Native 1920x1080 crops with the margin, 18 screens with the top bar: credits and pyroxene 18 of 18, AP 17 of 18.

Simulated native size (saved crops upscaled by 1493/1280) without the margin: AP 0 of 60, credits 56 of 58. A blurred upscale is not a native crop, but it shows how much the detector depends on size and margin.

## Limits of the sample
- The samples are not independent: few values repeat (14 AP, 14 credits, 10 pyroxene), and the same screens return.
- Tickets, student names and locations are small samples: all 12 location names, 9 different students.
- With the margin, tickets fell to 2 of 4 on the saved frames, possibly because the label and the number merge into one line; `lenient` reading accepts that, this score does not.
- A row cut off by the edge of a list is left out; such a row read `호시노(수영복)` as `호시니(스연보)`.
- English, Thai and Chinese are not measured.
