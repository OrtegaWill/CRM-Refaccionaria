import { describe, expect, it } from 'vitest';
import type { ListaDeVerificacion } from '@nucleo/taller';
import {
  capturaVacia,
  cuerpoDeAbrir,
  fechaPrometidaAIso,
  listaVigente,
  pasoDeCampo,
} from './recepcion-datos';

const TIPO = 't-camion';
const lista = (o: Partial<ListaDeVerificacion> & { id: string }): ListaDeVerificacion => ({
  nombre: 'Lista de prueba',
  momento: 'ingreso',
  tipoUnidadId: null,
  activa: true,
  version: 1,
  puntos: [{ id: `${o.id}-p`, texto: 'Luces', tipoRespuesta: 'si_no', obligatorio: false }],
  ...o,
});

describe('Lista vigente de la recepción (IT-410; SPEC-TAL-001 §6.1, punto 4)', () => {
  it('la propia del tipo gana a la general', () => {
    const v = listaVigente([lista({ id: 'g' }), lista({ id: 'p', tipoUnidadId: TIPO })], TIPO);
    expect(v?.id).toBe('p');
  });

  it('sin lista propia usa la general; las calidad y las inactivas no cuentan', () => {
    const v = listaVigente(
      [
        lista({ id: 'c', momento: 'calidad' }),
        lista({ id: 'i', activa: false }),
        lista({ id: 'g' }),
      ],
      TIPO,
    );
    expect(v?.id).toBe('g');
  });

  it('los puntos inactivos (quitados) no se muestran ni se piden', () => {
    const v = listaVigente(
      [
        lista({
          id: 'g',
          puntos: [
            { id: 'a', texto: 'Luces', tipoRespuesta: 'si_no', obligatorio: true, activo: true },
            { id: 'b', texto: 'Quitado', tipoRespuesta: 'si_no', obligatorio: true, activo: false },
          ],
        }),
      ],
      TIPO,
    );
    expect(v?.puntos.map((p) => p.id)).toEqual(['a']);
  });

  it('sin puntos activos no hay paso, y la propia vacía no cede a la general (regla del servidor)', () => {
    const vacia = lista({
      id: 'p',
      tipoUnidadId: TIPO,
      puntos: [{ id: 'x', texto: 'Q', tipoRespuesta: 'si_no', obligatorio: true, activo: false }],
    });
    expect(listaVigente([vacia, lista({ id: 'g' })], TIPO)).toBeNull();
    expect(listaVigente([], TIPO)).toBeNull();
  });
});

describe('Fecha prometida (IT-410: el servidor espera un instante)', () => {
  it('AAAA-MM-DD válida se manda como fecha y hora ISO del mismo día local', () => {
    const iso = fechaPrometidaAIso('2026-12-10');
    expect(iso).toMatch(/^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}\.\d{3}Z$/);
    const d = new Date(iso!);
    expect([d.getFullYear(), d.getMonth() + 1, d.getDate()]).toEqual([2026, 12, 10]);
  });

  it('un día que no existe o otro formato no se manda', () => {
    expect(fechaPrometidaAIso('2026-02-31')).toBeNull();
    expect(fechaPrometidaAIso('10/12/2026')).toBeNull();
    expect(fechaPrometidaAIso('')).toBeNull();
  });

  it('el cuerpo de «Abrir» lleva la fecha en ISO', () => {
    const c = {
      ...capturaVacia(),
      clienteId: 'c',
      unidadId: 'u',
      motivo: 'Ruido',
      fechaPrometida: '2026-12-10',
    };
    const cuerpo = cuerpoDeAbrir(c, {
      ordenId: 'o',
      borradorId: 'b',
      listaId: null,
      lectura: null,
      notaLectura: '',
      confirmarOrdenAbierta: false,
    });
    expect(cuerpo.fechaPrometida).toBe(fechaPrometidaAIso('2026-12-10'));
  });
});

describe('Paso de cada campo del detalle de BR-TAL-020 (IT-410)', () => {
  it.each([
    ['clienteId', 'cliente'],
    ['motivoIngreso', 'motivo'],
    ['sintomas', 'motivo'],
    ['fechaPrometida', 'ficha'],
    ['recepcion.lecturaUso', 'ficha'],
    ['recepcion.nivelCombustible', 'ficha'],
    ['recepcion.condiciones', 'ficha'],
    ['recepcion.listaId', 'lista'],
    ['recepcion.respuestas[p-1]', 'lista'],
    ['recepcion.pertenencias', 'pertenencias'],
    ['recepcion.pertenencias[0].descripcion', 'pertenencias'],
  ])('%s va en el paso %s', (campo, paso) => {
    expect(pasoDeCampo(campo)).toBe(paso);
  });
});
