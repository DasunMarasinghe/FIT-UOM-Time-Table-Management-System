import Dialog from '../../components/common/Dialog'

export interface SavedResult {
  title: string
  message: string
}

/** The Figma "… saved" card shown after a save or delete. */
export default function SavedDialog({ result, onClose }: { result: SavedResult; onClose: () => void }) {
  return (
    <Dialog title={result.title} description={result.message} onClose={onClose}>
      <div className="coord-dialog-buttons">
        <button type="button" className="coord-button-primary" onClick={onClose}>
          Continue
        </button>
      </div>
    </Dialog>
  )
}
