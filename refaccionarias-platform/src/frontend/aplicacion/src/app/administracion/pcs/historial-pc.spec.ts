import type { RegistroDeBitacora } from '@nucleo/control';
import { DIAS_DE_HISTORIAL, ENTIDAD_PC, detalleDeRegistro } from './historial-pc';

const registro = (valoresAnteriores: Record<string, unknown> | null): RegistroDeBitacora => ({
  id: 'b1',
  creadoEn: '2026-12-20T15:00:00Z',
  usuario: { id: 'u1', nombre: 'Ana' },
  entidad: 'pc',
  accion: 'autorizar_de_nuevo',
  valoresAnteriores,
});

describe('Historial de una PC (IT-851, tarea 7)', () => {
  it('usa la entidad «pc» de la bitácora de SYN y los últimos 31 días', () => {
    expect(ENTIDAD_PC).toBe('pc');
    expect(DIAS_DE_HISTORIAL).toBe(31);
  });

  it('de la huella anterior solo muestra sus primeros 8 caracteres', () => {
    const huella = 'f0e1d2c3b4a5968778695a4b3c2d1e0ff0e1d2c3b4a5968778695a4b3c2d1e0f';
    const d = detalleDeRegistro(registro({ huella }));
    expect(d).toBe('huella anterior f0e1d2c3…');
    expect(d).not.toContain(huella.slice(0, 9));
  });

  it('Q-011: la huella en base64, como la guarda la bitácora, se muestra en hexadecimal (8 caracteres)', () => {
    const hex = 'f0e1d2c3b4a5968778695a4b3c2d1e0ff0e1d2c3b4a5968778695a4b3c2d1e0f';
    const b64 = btoa(String.fromCharCode(...hex.match(/../g)!.map((h) => parseInt(h, 16))));
    expect(detalleDeRegistro(registro({ huella: b64 }))).toBe('huella anterior f0e1d2c3…');
    expect(detalleDeRegistro(registro({ huella: b64 }))).not.toContain(b64.slice(0, 8));
    expect(detalleDeRegistro(registro({ huella: 'no es huella!' }))).toBe('');
  });

  it('los demás campos van como vienen; sin cambios anteriores, nada', () => {
    expect(detalleDeRegistro(registro({ estado: 'revocada' }))).toBe('estado anterior: revocada');
    expect(detalleDeRegistro(registro(null))).toBe('');
  });
});
