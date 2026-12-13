/** Longest side of an uploaded photo. Sharp on a phone or laptop screen, a fraction of a camera original. */
export const MAX_PHOTO_EDGE = 1600
const QUALITY = 0.82
/** Photos already this small (and within the size limit) are kept as they are. */
const SMALL_ENOUGH = 400 * 1024

export function fitWithin(width: number, height: number, max = MAX_PHOTO_EDGE) {
  if (width <= max && height <= max) return { width, height }
  const scale = max / Math.max(width, height)
  return { width: Math.round(width * scale), height: Math.round(height * scale) }
}

/**
 * Resizes and re-encodes a photo as JPEG before upload, so a 3–5 MB camera photo becomes roughly 200–400 KB.
 * Keeps the original when it is already small, when shrinking would not help, or when the browser cannot read it.
 */
export async function shrinkImage(file: File): Promise<File> {
  if (!file.type.startsWith('image/')) return file
  let bitmap: ImageBitmap | null = null
  try {
    bitmap = await createImageBitmap(file, { imageOrientation: 'from-image' })
    const { width, height } = fitWithin(bitmap.width, bitmap.height)
    if (width === bitmap.width && height === bitmap.height && file.size <= SMALL_ENOUGH) return file
    const canvas = document.createElement('canvas')
    canvas.width = width
    canvas.height = height
    const context = canvas.getContext('2d')
    if (!context) return file
    context.fillStyle = '#fff' // JPEG has no transparency; PNG cut-outs get a white background
    context.fillRect(0, 0, width, height)
    context.drawImage(bitmap, 0, 0, width, height)
    const blob = await new Promise<Blob | null>(resolve => canvas.toBlob(resolve, 'image/jpeg', QUALITY))
    if (!blob || blob.size >= file.size) return file
    const name = `${file.name.replace(/\.[^.]+$/, '') || 'photo'}.jpg`
    return new File([blob], name, { type: 'image/jpeg', lastModified: Date.now() })
  } catch {
    return file
  } finally {
    bitmap?.close()
  }
}
