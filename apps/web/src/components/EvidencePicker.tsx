import { useEffect, useState } from 'react'
import { ImagePlus, Video, X } from 'lucide-react'

const imageTypes = ['image/jpeg', 'image/png', 'image/webp']
const videoTypes = ['video/mp4', 'video/webm', 'video/quicktime']
const maxImageBytes = 8 * 1024 * 1024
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

function Thumb({ file, onRemove }: { file: File; onRemove: () => void }) {
  const [url, setUrl] = useState('')
  useEffect(() => { const u = URL.createObjectURL(file); setUrl(u); return () => URL.revokeObjectURL(u) }, [file])
  return <figure className="evidence-thumb">
    {file.type.startsWith('video/') ? <video src={url} muted preload="metadata" /> : url && <img src={url} alt={file.name} />}
    <button type="button" aria-label={`Remove ${file.name}`} onClick={onRemove}><X size={14} /></button>
  </figure>
}

/** Up to maxImages photos and one short video, validated before upload. */
export function EvidencePicker({ images, video, onChange, maxImages = 3, maxVideoSeconds = 30 }: {
  images: File[]; video: File | null; onChange: (next: { images: File[]; video: File | null }) => void; maxImages?: number; maxVideoSeconds?: number
}) {
  const [error, setError] = useState('')

  const addImages = (files: FileList | null) => {
    setError('')
    const picked = Array.from(files ?? [])
    const valid = picked.filter(f => imageTypes.includes(f.type) && f.size <= maxImageBytes)
    if (valid.length < picked.length) setError('Photos must be JPG, PNG or WebP and under 8 MB each.')
    const room = maxImages - images.length
    if (valid.length > room) setError(`You can attach up to ${maxImages} photos.`)
    onChange({ images: [...images, ...valid.slice(0, Math.max(0, room))], video })
  }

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

  return <div className="evidence-picker">
    <div className="evidence-row">
      {images.map((file, i) => <Thumb key={`${file.name}-${i}`} file={file} onRemove={() => onChange({ images: images.filter((_, j) => j !== i), video })} />)}
      {video && <Thumb file={video} onRemove={() => onChange({ images, video: null })} />}
      {images.length < maxImages && <label className="evidence-add"><ImagePlus size={20} /><span>Add photo</span><small>{images.length}/{maxImages}</small><input type="file" accept={imageTypes.join(',')} multiple onChange={e => { addImages(e.target.files); e.target.value = '' }} /></label>}
      {!video && <label className="evidence-add"><Video size={20} /><span>Add video</span><small>Max {maxVideoSeconds}s</small><input type="file" accept={videoTypes.join(',')} onChange={e => { void addVideo(e.target.files?.[0]); e.target.value = '' }} /></label>}
    </div>
    {error && <p className="field-error" role="alert">{error}</p>}
  </div>
}
