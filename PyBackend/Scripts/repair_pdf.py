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

import sys
import os
import json

import pikepdf


def main():
    try:
        if len(sys.argv) < 2:
            print(json.dumps({"success": False, "error": "No arguments provided"}))
            return

        json_file_path = sys.argv[1]
        with open(json_file_path, "r", encoding="utf-8") as f:
            request = json.load(f)

        pdf_path = request.get("file_path")
        output_path = request.get("output_path")
        password = request.get("password") or ""

        if not pdf_path or not os.path.exists(pdf_path):
            print(json.dumps({"success": False, "error": f"PDF file not found: {pdf_path}"}))
            return

        if not output_path:
            print(json.dumps({"success": False, "error": "No output path provided"}))
            return

        output_dir = os.path.dirname(output_path)
        if output_dir:
            os.makedirs(output_dir, exist_ok=True)

        with pikepdf.open(pdf_path, password=password) as pdf:
            pdf.save(output_path)

        print(json.dumps({"success": True, "output_path": output_path}))
    except Exception as e:
        print(json.dumps({"success": False, "error": f"PDF repair failed: {str(e)}"}))


if __name__ == "__main__":
    main()
