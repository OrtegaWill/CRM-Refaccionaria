import { TestBed } from '@angular/core/testing';
import { SuperposicionServicio } from '@ui';
import { violacionesAxe } from '@ui/pruebas/axe';
import { boton, capa, conSesion, limpiar } from '../../pruebas/aplicacion';
import { FICHA_A, PERMISOS_BUSQUEDA, configurarAut, peticion } from '../../pruebas/aut';
import { permisos } from '../../pruebas/ter-cat';
import { DatosDeFicha, FichaDeParte } from './ficha-parte';

async function abrir(ficha: object | null, datos: Partial<DatosDeFicha> = {}, estado = 200) {
  const ctl = configurarAut();
  await conSesion(ctl, permisos(...PERMISOS_BUSQUEDA));
  const sup = TestBed.inject(SuperposicionServicio);
  sup.abrirPanel(FichaDeParte, {
    titulo: 'Ficha de la parte',
    datos: { conceptoId: 'k-1', configuracionId: null, listaPrecioId: null, ...datos },
  });
  await new Promise((r) => setTimeout(r));
  const q = peticion(ctl, 'partes/k-1/ficha');
  if (ficha) q.flush(ficha);
  else q.flush({}, { status: estado, statusText: 'x' });
  await new Promise((r) => setTimeout(r, 20));
  return { ctl, texto: () => capa().textContent ?? '', panel: () => capa() };
}

describe('Ficha de la parte (IT-032; SPEC-AUT-001 §5.1, FR-AUT-010, BR-AUT-006)', () => {
  afterEach(limpiar);

  it('con existencia: partes, alternos, alternativas, aplicaciones y el precio con acción vender', async () => {
    const m = await abrir(FICHA_A, { listaPrecioId: 'l-1' });
    const t = m.texto();
    expect(t).toContain('PRUEBA-0001');
    expect(t).toContain('ALT-0001');
    expect(t).toContain('Pieza de prueba verificar');
    expect(t).toContain('Disponible: 5');
    expect(t).toContain('123.45');
    expect(t).toContain('Se puede vender');
    expect(t).toContain('Delantera');
    expect(await violacionesAxe(m.panel())).toEqual([]);
  });

  it('IT-319: los botones de «Alternativas y sustitutos» bajan de renglón en lugar de ensanchar el panel', async () => {
    const m = await abrir(FICHA_A, { listaPrecioId: 'l-1' });
    const tabla = m
      .panel()
      .querySelector<HTMLElement>('table[aria-label="Alternativas y sustitutos"]')!;
    expect(tabla.classList.contains('tabla-alternativas')).toBe(true);
    const grupo = tabla.querySelector('button')!.parentElement!;
    expect(grupo.classList.contains('acciones-alternativa')).toBe(true);
    expect(getComputedStyle(grupo).flexWrap).toBe('wrap');
  });

  it('criterio 3: sin existencia no hay precio ni promesa, aunque el servidor lo mande; la acción es cotizar', async () => {
    const m = await abrir({
      ...FICHA_A,
      disponibilidad: { estado: 'agotado', existencia: 0 },
      precio: 999.99,
      accion: 'cotizar',
    });
    expect(m.texto()).not.toContain('999');
    expect(m.texto()).not.toContain('Precio:');
    expect(m.texto()).toContain('Sin existencia');
    expect(m.texto()).toContain('Cotizar');
    expect(m.texto()).toContain('no se promete precio ni entrega');
  });

  it('criterio 3: un precio sin la confirmación de existencia tampoco se muestra', async () => {
    const m = await abrir({
      ...FICHA_A,
      disponibilidad: undefined,
      precio: 321.0,
      accion: 'vender',
    });
    expect(m.texto()).not.toContain('321');
  });

  it('criterio 5: una pieza reemplazada avisa y ofrece la ficha de su sustituto', async () => {
    const m = await abrir({
      ...FICHA_A,
      sustitutoVigente: { conceptoId: 'k-5', codigo: 'COD-N5', nombre: 'Pieza de prueba nueva' },
    });
    expect(m.texto()).toContain('Pieza reemplazada');
    expect(m.texto()).toContain('COD-N5');
    (capa().querySelector('[data-ver-sustituto]') as HTMLElement).click();
    await new Promise((r) => setTimeout(r, 20));
    peticion(m.ctl, 'partes/k-5/ficha').flush({
      ...FICHA_A,
      concepto: { ...FICHA_A.concepto, id: 'k-5', codigo: 'COD-N5' },
    });
  });

  it('criterio 1: la compatibilidad con el vehículo se dice con palabras', async () => {
    const m = await abrir(
      {
        ...FICHA_A,
        compatibilidad: {
          estado: 'verificar',
          aplicacion: { id: 'a-9', posicion: 'trasera', lado: 'derecho', revisada: false },
        },
      },
      { configuracionId: 'cf-1' },
    );
    expect(m.texto()).toContain('Verificar');
    expect(m.texto()).toContain('Trasera');
    expect(m.texto()).not.toContain('Sin aplicación');
  });

  it('un concepto sin vínculo: sin aplicaciones no hay compatibilidad', async () => {
    const m = await abrir({
      ...FICHA_A,
      partes: [],
      numerosAlternos: [],
      alternativas: [],
      aplicaciones: { datos: [], pagina: 1, tamano: 20, total: 0 },
    });
    expect(m.texto()).toContain('sin aplicaciones no hay compatibilidad');
    expect(m.texto()).toContain('No hay aplicaciones');
    expect(m.texto()).toContain('No hay alternativas');
  });

  it('las aplicaciones se paginan con aplicacionesPagina', async () => {
    const m = await abrir({ ...FICHA_A, aplicaciones: { ...FICHA_A.aplicaciones, total: 45 } });
    boton(capa(), 'Siguiente')?.click();
    await new Promise((r) => setTimeout(r, 20));
    const q = peticion(m.ctl, 'partes/k-1/ficha', {
      aplicacionesPagina: '2',
      aplicacionesTamano: '20',
    });
    q.flush(FICHA_A);
  });

  it('un error se dice con reintento', async () => {
    const m = await abrir(null, {}, 500);
    expect(capa().querySelector('[data-error]')).not.toBeNull();
    expect(m.texto()).toContain('Reintentar');
  });

  it('criterio 3: una alternativa o sustituto sin existencia que trae precio no lo muestra', async () => {
    const m = await abrir(
      {
        ...FICHA_A,
        lista: { id: 'l-1', nombre: 'Lista de prueba', moneda: 'MXN', impuestoIncluido: true },
        alternativas: [
          {
            conceptoId: 'k-7',
            codigo: 'COD-Z7',
            nombre: 'Alternativa sin existencia',
            relacion: 'sustituye',
            tipoOpcion: 'generica',
            existencia: 0,
            precio: 4321.5,
          },
          {
            conceptoId: 'k-8',
            codigo: 'COD-Y8',
            nombre: 'Alternativa sin dato de existencia',
            relacion: 'equivalente',
            tipoOpcion: 'equivalente',
            precio: 8765.4,
          },
        ],
      },
      { listaPrecioId: 'l-1' },
    );
    expect(m.texto()).toContain('COD-Z7');
    expect(m.texto()).not.toContain('4,321');
    expect(m.texto()).not.toContain('4321');
    expect(m.texto()).not.toContain('8,765');
    expect(m.texto()).toContain('Sin existencia disponible');
  });

  it.each([
    [true, 'con impuesto incluido'],
    [false, 'sin impuesto incluido'],
  ])(
    'DEC-130: dice con qué lista están los precios (impuestoIncluido %s)',
    async (incluido, texto) => {
      await abrir(
        {
          ...FICHA_A,
          lista: {
            id: 'l-1',
            nombre: 'Lista de prueba',
            moneda: 'MXN',
            impuestoIncluido: incluido,
          },
        },
        { listaPrecioId: 'l-1' },
      );
      expect(capa().querySelector('[data-lista]')?.textContent).toContain(
        `«Lista de prueba» (MXN), ${texto}`,
      );
    },
  );

  it('la ficha nombra el vehículo contra el que evaluó la compatibilidad', async () => {
    const m = await abrir(
      { ...FICHA_A, compatibilidad: { estado: 'aplica' } },
      {
        configuracionId: 'cf-1',
        vehiculo: 'Marca de prueba Modelo de prueba 2020 · motor Motor de prueba 1.0',
      },
    );
    expect(capa().querySelector('[data-vehiculo-evaluado]')?.textContent).toContain(
      'Marca de prueba Modelo de prueba 2020',
    );
    expect(m.texto()).toContain('Aplica');
  });

  it('una compatibilidad desconocida dice «Sin dato» y no se presenta como compatible', async () => {
    await abrir({ ...FICHA_A, compatibilidad: { estado: 'raro' } }, { configuracionId: 'cf-1' });
    expect(capa().querySelector('[data-compat]')?.textContent).toContain('Sin dato');
    expect(capa().querySelector('[data-compat]')?.textContent).not.toContain('Aplica');
  });
});
