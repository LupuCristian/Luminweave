export function showModal(dialog) {
  if (dialog && !dialog.open) {
    dialog.showModal();
  }
}

export function close(dialog) {
  if (dialog?.open) {
    dialog.close();
  }
}
