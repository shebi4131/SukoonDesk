import { useEffect, useRef, useState } from 'react'
import { Mic, Square, Trash2 } from 'lucide-react'

const preferredTypes = ['audio/webm;codecs=opus', 'audio/webm', 'audio/mp4', 'audio/ogg']

function pickType() {
  if (typeof MediaRecorder === 'undefined') return null
  return preferredTypes.find(type => MediaRecorder.isTypeSupported(type)) ?? ''
}

const clock = (seconds: number) => `${Math.floor(seconds / 60)}:${String(Math.floor(seconds % 60)).padStart(2, '0')}`

/** Records one voice note, stopping automatically at maxSeconds. */
export function VoiceRecorder({ maxSeconds = 60, value, onChange }: { maxSeconds?: number; value: Blob | null; onChange: (blob: Blob | null) => void }) {
  const [recording, setRecording] = useState(false)
  const [elapsed, setElapsed] = useState(0)
  const [error, setError] = useState('')
  const [url, setUrl] = useState<string | null>(null)
  const recorder = useRef<MediaRecorder | null>(null)
  const timer = useRef<number | null>(null)
  const supported = pickType() !== null

  useEffect(() => {
    if (!value) { setUrl(null); return }
    const next = URL.createObjectURL(value)
    setUrl(next)
    return () => URL.revokeObjectURL(next)
  }, [value])

  useEffect(() => () => { if (timer.current) window.clearInterval(timer.current); recorder.current?.stream.getTracks().forEach(t => t.stop()) }, [])

  const stop = () => {
    if (timer.current) { window.clearInterval(timer.current); timer.current = null }
    if (recorder.current?.state === 'recording') recorder.current.stop()
    setRecording(false)
  }

  const start = async () => {
    setError('')
    try {
      const stream = await navigator.mediaDevices.getUserMedia({ audio: true })
      const type = pickType() || undefined
      const media = new MediaRecorder(stream, type ? { mimeType: type } : undefined)
      const chunks: Blob[] = []
      media.ondataavailable = e => { if (e.data.size) chunks.push(e.data) }
      media.onstop = () => {
        stream.getTracks().forEach(t => t.stop())
        onChange(new Blob(chunks, { type: (media.mimeType || 'audio/webm').split(';')[0] }))
      }
      recorder.current = media
      media.start(250)
      setElapsed(0)
      setRecording(true)
      const began = Date.now()
      timer.current = window.setInterval(() => {
        const seconds = (Date.now() - began) / 1000
        setElapsed(seconds)
        if (seconds >= maxSeconds) stop()
      }, 200)
    } catch {
      setError('Microphone access was blocked. Allow the microphone in your browser settings, or describe the problem in writing.')
    }
  }

  if (!supported) return <p className="media-note">Voice notes are not supported in this browser.</p>

  return <div className={`voice-recorder ${recording ? 'is-recording' : ''}`}>
    {recording ? <>
      <span className="rec-dot" aria-hidden="true" />
      <span className="voice-time" aria-live="polite">{clock(elapsed)} / {clock(maxSeconds)}</span>
      <div className="voice-meter" aria-hidden="true"><span style={{ width: `${Math.min(100, (elapsed / maxSeconds) * 100)}%` }} /></div>
      <button type="button" className="button button-ghost" onClick={stop}><Square size={15} /> Stop</button>
    </> : value && url ? <>
      <audio controls src={url} preload="metadata" />
      <button type="button" className="icon-button" aria-label="Delete voice note" onClick={() => onChange(null)}><Trash2 size={16} /></button>
      <button type="button" className="button button-ghost" onClick={start}><Mic size={15} /> Record again</button>
    </> : <>
      <button type="button" className="button button-ghost" onClick={start}><Mic size={15} /> Record a voice note</button>
      <small>Up to {maxSeconds} seconds. Recording stops automatically.</small>
    </>}
    {error && <p className="field-error">{error}</p>}
  </div>
}
