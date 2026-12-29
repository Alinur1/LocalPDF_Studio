/**
 * LocalPDF Studio - Offline PDF Toolkit
 * ======================================
 * 
 * @author      Md. Alinur Hossain <alinur1160@gmail.com>
 * @license     AGPL 3.0 (GNU Affero General Public License version 3)
 * @website     https://alinur1.github.io/LocalPDF_Studio_Website/
 * @repository  https://github.com/Alinur1/LocalPDF_Studio
 * 
 * Copyright (c) 2025 Md. Alinur Hossain. All rights reserved.
 * 
 * Architecture:
 * - Frontend: Electron + HTML/CSS/JS
 * - Backend: ASP.NET Core Web API, Python
 * - PDF Engine: PdfSharp + Mozilla PDF.js
**/


// src/main/services/metadataService.test.js

const { test } = require('node:test');
const assert = require('node:assert');
const { PDFDocument } = require('pdf-lib');
const { setKeywords } = require('./metadataService.js');

async function saveAndReload(keywords) {
    const pdfDoc = await PDFDocument.create();
    pdfDoc.addPage();
    setKeywords(pdfDoc, keywords);
    const reloaded = await PDFDocument.load(await pdfDoc.save(), { updateMetadata: false });
    return reloaded.getKeywords();
}

test('keywords are saved as typed', async () => {
    for (const keywords of [
        'machine learning, data science',
        'বাংলা ভাষা, শিক্ষা',
        'a,b;c',
        'single'
    ]) {
        assert.strictEqual(await saveAndReload(keywords), keywords);
    }
});

test('empty keywords stay empty', async () => {
    assert.strictEqual(await saveAndReload(''), '');
    assert.strictEqual(await saveAndReload(undefined), '');
});
