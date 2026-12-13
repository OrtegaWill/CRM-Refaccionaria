/**
 * El reloj del servidor (SPEC-TAL-003 §6.1 puntos 4 y 11): la hora con la que respondió más lo transcurrido desde
 * entonces, medido con el reloj monótono. La hora del aparato no interviene; sin hora del servidor no hay cronómetro.
 */
export class RelojDelServidor {
  private base: number | null = null;
  private en = 0;

  fijar(horaDelServidor: number | null): void {
    this.base = horaDelServidor;
    this.en = performance.now();
  }

  ahora(): number | null {
    return this.base === null ? null : this.base + (performance.now() - this.en);
  }
}

/** Segundos trabajados: lo ya cerrado más el tramo abierto, hasta la hora del servidor. */
export function segundosTrabajados(
  minutosReales: number,
  tramoAbiertoDesde: string | null,
  ahoraDelServidor: number | null,
): number {
  const cerrado = minutosReales * 60;
  const desde = tramoAbiertoDesde ? Date.parse(tramoAbiertoDesde) : NaN;
  if (ahoraDelServidor === null || Number.isNaN(desde)) return cerrado;
  return cerrado + Math.max(0, Math.floor((ahoraDelServidor - desde) / 1000));
}

export function duracion(segundos: number): string {
  const dos = (n: number) => String(n).padStart(2, '0');
  return `${Math.floor(segundos / 3600)}:${dos(Math.floor((segundos % 3600) / 60))}:${dos(segundos % 60)}`;
}
