# LocalPDF Studio - Offline PDF Toolkit
# ======================================

# @author      Md. Alinur Hossain <alinur1160@gmail.com>
# @license     AGPL 3.0 (GNU Affero General Public License version 3)
# @website     https://alinur1.github.io/LocalPDF_Studio_Website/
# @repository  https://github.com/Alinur1/LocalPDF_Studio

# Copyright (c) 2025 Md. Alinur Hossain. All rights reserved.

# Architecture:
# - Frontend: Electron + HTML/CSS/JS
# - Backend: ASP.NET Core Web API, Python
# - PDF Engine: PdfSharp + Mozilla PDF.js

import os
import sys
import unittest

from PIL import ImageChops, ImageStat

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "Scripts"))

from add_watermark import create_high_quality_image, needs_shaping


def draw(text):
    return create_high_quality_image(text, 48, "#000000", 100, 0)


class IndicWatermarkTest(unittest.TestCase):
    def test_letters_are_not_empty_boxes(self):
        # without a font for them, different letters give the same box
        for first, second in ("কখ", "कख", "கங"):
            self.assertNotEqual(draw(first).tobytes(), draw(second).tobytes())

    def test_consonants_are_joined(self):
        self.assertLess(draw("ক্ষ").width, draw("কষ").width)

    def test_vowel_sign_goes_before_its_consonant(self):
        # ে is typed after ক and drawn on its left, so both images end with ক
        def ink(text):
            alpha = draw(text).getchannel("A")
            return alpha.crop(alpha.getbbox())

        alone, joined = ink("ক"), ink("কে")
        right = joined.crop((joined.width - alone.width, 0, joined.width, joined.height))
        right = right.crop(right.getbbox())
        difference = ImageChops.difference(right.resize(alone.size), alone)
        self.assertLess(ImageStat.Stat(difference).mean[0], 25)

    def test_other_text_is_left_to_pillow(self):
        for text in ("CONFIDENTIAL", "机密", "Секретно", ""):
            self.assertFalse(needs_shaping(text))


if __name__ == "__main__":
    unittest.main()
