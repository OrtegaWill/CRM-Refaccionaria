/** Estilos comunes de las pantallas del portal: solo tokens del Design System (escritorio y teléfono, §11). */
export const ESTILOS_PORTAL = `
  :host { display: block; }
  .tarjeta {
    display: flex;
    flex-direction: column;
    gap: var(--space-4);
    max-width: 32rem;
    margin: 0 auto;
    padding: var(--space-6) var(--space-4);
  }
  .acciones { display: flex; flex-wrap: wrap; gap: var(--space-3); }
  .secreto {
    font-family: var(--font-mono);
    overflow-wrap: anywhere;
    padding: var(--space-3);
    border: 1px solid var(--border);
    border-radius: var(--radius-md);
  }
  .lista { list-style: none; margin: 0; padding: 0; display: flex; flex-direction: column; gap: var(--space-3); }
  .fila {
    display: flex;
    flex-wrap: wrap;
    justify-content: space-between;
    gap: var(--space-3);
    padding: var(--space-3);
    border: 1px solid var(--border);
    border-radius: var(--radius-md);
  }
`;
