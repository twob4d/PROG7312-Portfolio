export async function scanImage(dataUrl) {
    if (!('BarcodeDetector' in window)) {
        throw new Error('BarcodeDetector is not supported by this browser.');
    }

    const response = await fetch(dataUrl);
    const blob = await response.blob();
    const bitmap = await createImageBitmap(blob);
    try {
        const supported = await BarcodeDetector.getSupportedFormats();
        const formats = ['qr_code', 'code_128', 'code_39', 'ean_13', 'ean_8', 'upc_a', 'upc_e']
            .filter(format => supported.includes(format));
        const detector = formats.length ? new BarcodeDetector({ formats }) : new BarcodeDetector();
        const matches = await detector.detect(bitmap);
        return matches[0]?.rawValue ?? null;
    } finally {
        bitmap.close();
    }
}
