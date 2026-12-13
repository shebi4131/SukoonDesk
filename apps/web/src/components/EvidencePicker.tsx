import { useEffect, useMemo, useState } from 'react'
import { ImagePlus, Play, Video, X } from 'lucide-react'
import { Lightbox } from './Lightbox'
import { shrinkImage } from '../lib/shrinkImage'

const imageTypes = ['image/jpeg', 'image/png', 'image/webp']
/** Video uploads are switched off for now to keep storage small. Set to true to offer them again. */
export const videoUploadsEnabled = false

const videoTypes = ['video/mp4', 'video/webm', 'video/quicktime']
const maxImageBytes = 8 * 1024 * 1024
/** Camera originals up to this size are accepted, then shrunk on the device before upload. */
const maxOriginalImageBytes = 40 * 1024 * 1024
const maxVideoBytes = 25 * 1024 * 1024

function videoDuration(file: File) {
  return new Promise<number>((resolve, reject) => {
    const video = document.createElement('video')
    const url = URL.createObjectURL(file)
    video.preload = 'metadata'
    video.onloadedmetadata = () => { URL.revokeObjectURL(url); resolve(video.duration) }
    video.onerror = () => { URL.revokeObjectURL(url); reject(new Error('unreadable')) }
    video.src = url
  })
}

/** Object URLs for picked files, released when the files change or the picker goes away. */
function usePreviewUrls(files: File[]) {
  const [urls, setUrls] = useState<string[]>([])
  useEffect(() => {
    const made = files.map(f => URL.createObjectURL(f))
    // eslint-disable-next-line react-hooks/set-state-in-effect -- object URLs must be created and revoked with the files
    setUrls(made)
    return () => made.forEach(u => URL.revokeObjectURL(u))
  }, [files])
  return urls
}

function Thumbs({ files, onRemove, videoFile = null, onRemoveVideo }: { files: File[]; onRemove: (i: number) => void; videoFile?: File | null; onRemoveVideo?: () => void }) {
  const urls = usePreviewUrls(files)
  const videoFiles = useMemo(() => videoFile ? [videoFile] : [], [videoFile])
  const [videoUrl] = usePreviewUrls(videoFiles)
  const [open, setOpen] = useState<number | null>(null)
  return <>
    {files.map((file, i) => urls[i] && <figure className="pp-thumb" key={`${file.name}-${i}`}>
      <button type="button" className="pp-open" onClick={() => setOpen(i)} aria-label={`Preview ${file.name}`}><img src={urls[i]} alt="" /></button>
      <button type="button" className="pp-remove" aria-label={`Remove ${file.name}`} onClick={() => onRemove(i)}><X size={13} strokeWidth={2.6} /></button>
    </figure>)}
    {videoFile && videoUrl && <figure className="pp-thumb is-video">
      <video src={videoUrl} muted playsInline preload="metadata" />
      <span className="pp-play"><Play size={14} fill="currentColor" /></span>
      <button type="button" className="pp-remove" aria-label={`Remove ${videoFile.name}`} onClick={onRemoveVideo}><X size={13} strokeWidth={2.6} /></button>
    </figure>}
    {open !== null && <Lightbox items={files.map((f, i) => ({ url: urls[i], name: f.name }))} index={open} onIndex={setOpen} onClose={() => setOpen(null)} />}
  </>
}

/** Checks picked photos, then shrinks them on the device so uploads stay small. */
async function prepareImages(picked: File[], current: number, max: number) {
  const room = Math.max(0, max - current)
  const typed = picked.filter(f => imageTypes.includes(f.type) && f.size <= maxOriginalImageBytes)
  let error = typed.length < picked.length ? 'Photos must be JPG, PNG or WebP.' : ''
  if (typed.length > room) error = `You can attach up to ${max} photo${max === 1 ? '' : 's'}.`
  const shrunk = await Promise.all(typed.slice(0, room).map(shrinkImage))
  const accepted = shrunk.filter(f => f.size <= maxImageBytes)
  if (accepted.length < shrunk.length) error = 'A photo is too large even after resizing. Try another photo.'
  return { accepted, error }
}

/** Photos only, with previews. Used for replies and proof of completed work. */
export function PhotoPicker({ photos, onChange, max = 3, label = 'Add photo' }: { photos: File[]; onChange: (files: File[]) => void; max?: number; label?: string }) {
  const [error, setError] = useState('')
  const [preparing, setPreparing] = useState(false)
  return <div className="pp">
    <div className="pp-row">
      <Thumbs files={photos} onRemove={i => onChange(photos.filter((_, j) => j !== i))} />
      {photos.length < max && <label className="pp-add"><ImagePlus size={18} /><span>{preparing ? 'Preparing…' : label}</span>{max > 1 && <small>{photos.length}/{max}</small>}
        <input type="file" accept={imageTypes.join(',')} multiple={max > 1} disabled={preparing} onChange={async e => {
          const picked = Array.from(e.target.files ?? []); e.target.value = ''
          setPreparing(true); const r = await prepareImages(picked, photos.length, max); setPreparing(false)
          setError(r.error); onChange([...photos, ...r.accepted])
        }} />
      </label>}
    </div>
    {error && <p className="field-error" role="alert">{error}</p>}
  </div>
}

/** Up to maxImages photos and one short video, validated before upload. */
export function EvidencePicker({ images, video, onChange, maxImages = 3, maxVideoSeconds = 30 }: {
  images: File[]; video: File | null; onChange: (next: { images: File[]; video: File | null }) => void; maxImages?: number; maxVideoSeconds?: number
}) {
  const [error, setError] = useState('')
  const [preparing, setPreparing] = useState(false)

  const addVideo = async (file: File | undefined) => {
    setError('')
    if (!file) return
    if (!videoTypes.includes(file.type)) { setError('Videos must be MP4, WebM or MOV.'); return }
    if (file.size > maxVideoBytes) { setError('The video must be under 25 MB.'); return }
    try {
      const seconds = await videoDuration(file)
      if (seconds > maxVideoSeconds + 0.5) { setError(`The video is ${Math.round(seconds)} seconds long. Trim it to ${maxVideoSeconds} seconds or less.`); return }
    } catch { setError('This video could not be read. Try another file.'); return }
    onChange({ images, video: file })
  }

  return <div className="pp">
    <div className="pp-row">
      <Thumbs files={images} onRemove={i => onChange({ images: images.filter((_, j) => j !== i), video })} videoFile={video} onRemoveVideo={() => onChange({ images, video: null })} />
      {images.length < maxImages && <label className="pp-add"><ImagePlus size={18} /><span>{preparing ? 'Preparing…' : 'Add photo'}</span><small>{images.length}/{maxImages}</small>
        <input type="file" accept={imageTypes.join(',')} multiple disabled={preparing} onChange={async e => {
          const picked = Array.from(e.target.files ?? []); e.target.value = ''
          setPreparing(true); const r = await prepareImages(picked, images.length, maxImages); setPreparing(false)
          setError(r.error); onChange({ images: [...images, ...r.accepted], video })
        }} />
      </label>}
      {videoUploadsEnabled && !video && <label className="pp-add"><Video size={18} /><span>Add video</span><small>Up to {maxVideoSeconds}s</small><input type="file" accept={videoTypes.join(',')} onChange={e => { void addVideo(e.target.files?.[0]); e.target.value = '' }} /></label>}
    </div>
    {error && <p className="field-error" role="alert">{error}</p>}
  </div>
}
