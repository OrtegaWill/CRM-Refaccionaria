/** Un plazo de entrega en días, con su unidad. Sin plazo, el texto lo dice: nunca se muestra como cero. */
export const plazo = (dias: number | null | undefined): string =>
  dias === null || dias === undefined ? 'Sin plazo' : dias === 1 ? '1 día' : `${dias} días`;
