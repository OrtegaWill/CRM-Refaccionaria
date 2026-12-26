import { TestBed } from '@angular/core/testing';
import { FilasServicio } from '@ui/pesados';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  asentar,
  boton,
  capa,
  conSesion,
  escribir,
  limpiar,
  simularMedidasDeTabla,
} from '../../pruebas/aplicacion';
import {
  CONFIG_A,
  CONFIG_SIN_MOTOR,
  FICHA_A,
  PERMISOS_BUSQUEDA,
  RES_APLICA,
  RES_NUEVA,
  RES_REEMPLAZADA,
  RES_SIN_APLICACION,
  RES_SIN_VEHICULO,
  RES_VERIFICAR,
  configurarAut,
  elegirVehiculoPorDialogo,
  pendientes,
  peticion,
  respuestaDeBusqueda,
} from '../../pruebas/aut';
import { permisos } from '../../pruebas/ter-cat';
import { BusquedaMostrador } from './busqueda-mostrador';

const espera = (ms = 400) => new Promise((r) => setTimeout(r, ms));
const pausa = () => espera(320);

async function montar(p: string[] = PERMISOS_BUSQUEDA, listas = true) {
  const ctl = configurarAut();
  await conSesion(ctl, permisos(...p));
  const f = TestBed.createComponent(BusquedaMostrador);
  f.detectChanges();
  if (listas && p.includes('cat.precio.consultar')) {
    ctl
      .expectOne((r) => r.url === '/api/v1/cat/listas-precio')
      .flush({ datos: [], pagina: 1, tamano: 200, total: 0 });
  }
  await asentar(f);
  const el = f.nativeElement as HTMLElement;
  const campo = el.querySelector('ui-busqueda input') as HTMLInputElement;
  return { f, ctl, el, campo };
}

async function buscar(m: Awaited<ReturnType<typeof montar>>, texto: string, respuesta: object) {
  escribir(m.campo, texto);
  await pausa();
  peticion(m.ctl, 'busqueda', { q: texto }).flush(respuesta);
  await asentar(m.f);
}

describe('Búsqueda de mostrador (IT-032; SPEC-AUT-001 §5.1, FR-AUT-008)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  it('sin criterio no pide nada y dice cómo empezar', async () => {
    const m = await montar();
    expect(m.el.querySelector('[data-inicio]')).not.toBeNull();
    expect(pendientes(m.ctl, 'busqueda')).toEqual([]);
  });

  it('sin permiso de consulta, la pantalla lo dice y no pide nada', async () => {
    const m = await montar(['inv.existencia.consultar']);
    expect(m.el.textContent).toContain('No tienes permiso para consultar partes');
    expect(m.el.querySelector('ui-busqueda')).toBeNull();
  });

  it('pide solo q (y la paginación): ni empresa ni sucursal, ni el vehículo si no hay', async () => {
    const m = await montar();
    escribir(m.campo, 'ddnc 9911');
    await pausa();
    const q = peticion(m.ctl, 'busqueda', { q: 'ddnc 9911', pagina: '1', tamano: '50' });
    expect(q.request.params.keys().sort()).toEqual(['pagina', 'q', 'tamano']);
    q.flush(respuestaDeBusqueda([RES_SIN_VEHICULO]));
    await asentar(m.f);
    expect(m.el.textContent).toContain('Pieza de prueba sin vehículo');
    // Sin vehículo no hay compatibilidad que afirmar: ni columna ni insignia.
    expect(m.el.textContent).not.toContain('Compatibilidad');
  });

  it('criterio 1: «aplica», «verificar» y «sin aplicación» se dicen con palabras distintas', async () => {
    const m = await montar();
    await elegirVehiculoPorDialogo(m.f, m.ctl, m.el);
    peticion(m.ctl, 'busqueda', { configuracionId: 'cf-1' }).flush(
      respuestaDeBusqueda([RES_APLICA, RES_VERIFICAR, RES_SIN_APLICACION]),
    );
    await asentar(m.f);
    const filas = Array.from(m.el.querySelectorAll('[role="row"]')).map((x) => x.textContent ?? '');
    const de = (codigo: string) => filas.find((t) => t.includes(codigo)) ?? '';
    expect(de('COD-A1')).toContain('Aplica');
    expect(de('COD-A1')).not.toContain('Verificar');
    expect(de('COD-V2')).toContain('Verificar');
    expect(de('COD-V2')).not.toContain('Sin aplicación');
    expect(de('COD-S3')).toContain('Sin aplicación');
    expect(de('COD-S3')).not.toContain('Verificar');
    expect(de('COD-S3')).not.toContain('Aplica ');
  });

  it('criterio 3: sin existencia no hay precio ni promesa, aunque el servidor lo mande; la acción es cotizar', async () => {
    const m = await montar();
    await buscar(m, 'pieza', respuestaDeBusqueda([RES_APLICA, RES_SIN_APLICACION]));
    const filas = Array.from(m.el.querySelectorAll('[role="row"]')).map((x) => x.textContent ?? '');
    const sin = filas.find((t) => t.includes('COD-S3')) ?? '';
    expect(sin).not.toContain('777');
    expect(sin).toContain('Sin existencia');
    expect(sin).toContain('Cotizar');
    expect(sin).not.toContain('Disponible para vender');
    const con = filas.find((t) => t.includes('COD-A1')) ?? '';
    expect(con).toContain('123.45');
    expect(con).toContain('Disponible para vender');
  });

  it('criterio 3: sin el permiso de precios no hay columna de precio', async () => {
    const m = await montar(['cat.producto.consultar', 'inv.existencia.consultar']);
    await buscar(m, 'pieza', respuestaDeBusqueda([RES_APLICA]));
    expect(m.el.textContent).not.toContain('Precio');
    expect(m.el.textContent).not.toContain('123.45');
  });

  it('criterio 5: la pieza reemplazada y su sustituto salen los dos, la vieja primero y con aviso', async () => {
    const m = await montar();
    await buscar(m, 'pieza', respuestaDeBusqueda([RES_REEMPLAZADA, RES_NUEVA]));
    const filas = Array.from(m.el.querySelectorAll('[role="row"]')).map((x) => x.textContent ?? '');
    const vieja = filas.findIndex((t) => t.trimStart().startsWith('COD-R4'));
    const nueva = filas.findIndex((t) => t.trimStart().startsWith('COD-N5'));
    expect(vieja).toBeGreaterThan(-1);
    expect(nueva).toBeGreaterThan(vieja);
    expect(filas[vieja]).toContain('Reemplazada por COD-N5');
    expect(m.el.querySelector('[data-reemplazada]')).not.toBeNull();
  });

  it('criterio 4: no reordena nada: pinta el orden del servidor', async () => {
    const m = await montar();
    await buscar(m, 'pieza', respuestaDeBusqueda([RES_SIN_VEHICULO, RES_NUEVA, RES_APLICA]));
    const codigos = Array.from(m.el.querySelectorAll('[role="row"]'))
      .map((x) => /COD-[A-Z]\d/.exec(x.textContent ?? '')?.[0])
      .filter(Boolean);
    expect(codigos).toEqual(['COD-X6', 'COD-N5', 'COD-A1']);
  });

  it('criterio 6: una búsqueda vieja que llega tarde no pisa a la nueva', async () => {
    const m = await montar();
    escribir(m.campo, 'ab');
    await pausa();
    const vieja = peticion(m.ctl, 'busqueda', { q: 'ab' });
    escribir(m.campo, 'abc');
    await pausa();
    const nueva = peticion(m.ctl, 'busqueda', { q: 'abc' });
    nueva.flush(respuestaDeBusqueda([RES_NUEVA]));
    await asentar(m.f);
    vieja.flush(respuestaDeBusqueda([RES_APLICA]));
    await asentar(m.f);
    expect(m.el.textContent).toContain('COD-N5');
    expect(m.el.textContent).not.toContain('COD-A1');
  });

  it('no pierde teclas al escribir rápido y el foco no se mueve mientras busca', async () => {
    const m = await montar();
    m.campo.focus();
    let texto = '';
    for (const c of 'DDNC9911') {
      texto += c;
      escribir(m.campo, texto);
    }
    await pausa();
    const q = peticion(m.ctl, 'busqueda', { q: 'DDNC9911' });
    // Mientras el servidor responde se siguen escribiendo teclas: el campo no se deshabilita ni se recrea.
    texto += '0';
    escribir(m.campo, texto);
    expect(m.campo.disabled).toBe(false);
    expect(m.campo.value).toBe('DDNC99110');
    q.flush(respuestaDeBusqueda([RES_APLICA]));
    await asentar(m.f);
    expect(m.el.querySelector('ui-busqueda input')).toBe(m.campo);
    expect(m.campo.value).toBe('DDNC99110');
    expect(document.activeElement).toBe(m.campo);
  });

  it('Enter busca al instante y abre la ficha del primer resultado; el foco vuelve al campo al cerrarla', async () => {
    const m = await montar();
    m.campo.focus();
    escribir(m.campo, 'ddnc9911');
    m.campo.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', bubbles: true }));
    // Sin esperar el retardo: la lectura de un código de barras termina con Enter.
    peticion(m.ctl, 'busqueda', { q: 'ddnc9911' }).flush(
      respuestaDeBusqueda([RES_APLICA, RES_VERIFICAR]),
    );
    await asentar(m.f);
    peticion(m.ctl, 'partes/k-1/ficha').flush(FICHA_A);
    await asentar(m.f);
    expect(capa().textContent).toContain('PRUEBA-0001');
    capa()
      .querySelector('.ui-panel-lateral')
      ?.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', keyCode: 27, bubbles: true }));
    await asentar(m.f);
    expect(document.querySelector('.ui-panel-lateral')).toBeNull();
    expect(document.activeElement).toBe(m.campo);
  });

  it('Enter con lo ya buscado en pantalla abre el primer resultado sin pedir otra vez', async () => {
    const m = await montar();
    await buscar(m, 'pieza', respuestaDeBusqueda([RES_APLICA]));
    m.campo.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', bubbles: true }));
    await asentar(m.f);
    expect(pendientes(m.ctl, 'busqueda')).toEqual([]);
    peticion(m.ctl, 'partes/k-1/ficha').flush(FICHA_A);
  });

  it('F2 enfoca la búsqueda', async () => {
    const m = await montar();
    (m.el.querySelector('[data-elegir-vehiculo]') as HTMLElement).focus();
    document.dispatchEvent(new KeyboardEvent('keydown', { key: 'F2', bubbles: true }));
    expect(document.activeElement).toBe(m.campo);
  });

  it('criterio 2: sin motor el servidor responde 422 y la pantalla pide el motor; nunca lo rellena', async () => {
    const m = await montar();
    await elegirVehiculoPorDialogo(m.f, m.ctl, m.el, 'Sin motor registrado', [
      CONFIG_A,
      CONFIG_SIN_MOTOR,
    ]);
    peticion(m.ctl, 'busqueda', { configuracionId: 'cf-3' }).flush(
      {
        codigo: 'aut.configuracion.motor_requerido',
        motores: [
          { configuracionId: 'cf-1', motor: 'Motor de prueba 1.0' },
          { configuracionId: 'cf-2', motor: 'Motor de prueba 2.0' },
        ],
      },
      { status: 422, statusText: 'Unprocessable Entity' },
    );
    await asentar(m.f);
    const aviso = m.el.querySelector('[data-motor-requerido]') as HTMLElement;
    expect(aviso).not.toBeNull();
    expect(m.el.querySelector('[role="row"] [data-precio]')).toBeNull();
    expect(pendientes(m.ctl, 'busqueda')).toEqual([]);
    // Elegir el motor repite la búsqueda con esa configuración, y solo con esa.
    const { elegirOpcion } = await import('../../pruebas/inv');
    await elegirOpcion(() => asentar(m.f), aviso, 'Motor del vehículo', 'Motor de prueba 2.0');
    peticion(m.ctl, 'busqueda', { configuracionId: 'cf-2' }).flush(
      respuestaDeBusqueda([RES_APLICA]),
    );
    await asentar(m.f);
    expect(m.el.textContent).toContain('COD-A1');
    expect(m.el.querySelector('[data-motor-requerido]')).toBeNull();
  });

  it('el aviso `aut.motor_requerido` de la respuesta se dice', async () => {
    const m = await montar();
    await buscar(
      m,
      'pieza',
      respuestaDeBusqueda([RES_APLICA], {
        avisos: [{ codigo: 'aut.motor_requerido', tipoParteIds: ['t-1'] }],
      }),
    );
    expect(m.el.querySelector('[data-aviso-motor]')).not.toBeNull();
  });

  it('criterio 7: sin resultados ofrece quitar el vehículo, buscar más amplio, navegar por vehículo y cotizar', async () => {
    const m = await montar();
    await elegirVehiculoPorDialogo(m.f, m.ctl, m.el);
    peticion(m.ctl, 'busqueda', { configuracionId: 'cf-1' }).flush(
      respuestaDeBusqueda([RES_APLICA]),
    );
    await asentar(m.f);
    escribir(m.campo, 'zz9999');
    await pausa();
    peticion(m.ctl, 'busqueda', { q: 'zz9999', configuracionId: 'cf-1' }).flush(
      respuestaDeBusqueda([], {
        sugerencias: [{ tipo: 'navegarPorVehiculo' }, { tipo: 'busquedaAmplia' }],
      }),
    );
    await asentar(m.f);
    const vacio = m.el.querySelector('[data-sin-resultados]') as HTMLElement;
    expect(vacio).not.toBeNull();
    expect(vacio.textContent).toContain('Quitar el vehículo');
    expect(vacio.textContent).toContain('Buscar más amplio');
    expect(vacio.textContent).toContain('Navegar por vehículo');
    expect(vacio.textContent).toContain('cotízala');
    (vacio.querySelector('[data-ampliar]') as HTMLElement).click();
    await asentar(m.f);
    peticion(m.ctl, 'busqueda', { q: 'zz9999', amplia: 'true' }).flush(
      respuestaDeBusqueda([RES_APLICA]),
    );
    await asentar(m.f);
    expect(m.el.textContent).toContain('COD-A1');
  });

  it('la búsqueda amplia no se ofrece con menos de 4 caracteres', async () => {
    const m = await montar();
    await buscar(m, 'ab', respuestaDeBusqueda([]));
    expect(m.el.querySelector('[data-sin-resultados]')).not.toBeNull();
    expect(m.el.querySelector('[data-ampliar]')).toBeNull();
  });

  it('el mismo número en varias marcas: se desambigua y la marca filtra', async () => {
    const m = await montar();
    await buscar(
      m,
      'ddnc9911',
      respuestaDeBusqueda([RES_APLICA], {
        desambiguar: {
          motivo: 'variasMarcas',
          marcas: [
            { id: 'mc-1', nombre: 'Marca uno', coincidencias: 2 },
            { id: 'mc-2', nombre: 'Marca dos', coincidencias: 1 },
          ],
        },
      }),
    );
    (m.el.querySelector('[data-marca-id="mc-2"]') as HTMLElement).click();
    await asentar(m.f);
    peticion(m.ctl, 'busqueda', { q: 'ddnc9911', marcaId: 'mc-2' }).flush(
      respuestaDeBusqueda([RES_APLICA]),
    );
    await asentar(m.f);
    expect(m.el.textContent).toContain('Marca: Marca dos');
  });

  it('un error del servidor se dice como error, con reintento, nunca como «sin resultados»', async () => {
    const m = await montar();
    escribir(m.campo, 'pieza');
    await pausa();
    peticion(m.ctl, 'busqueda', { q: 'pieza' }).flush({}, { status: 500, statusText: 'x' });
    await asentar(m.f);
    expect(m.el.querySelector('[data-error]')).not.toBeNull();
    expect(m.el.querySelector('[data-sin-resultados]')).toBeNull();
  });

  it('la cantidad de otra sesión no queda: al cambiar la sesión se borran resultados y vehículo', async () => {
    const m = await montar();
    await buscar(m, 'pieza', respuestaDeBusqueda([RES_APLICA]));
    expect(m.el.textContent).toContain('123.45');
    const { SesionServicio } = await import('@nucleo');
    TestBed.inject(SesionServicio).cerrarLocal('usuario');
    await asentar(m.f);
    expect(m.el.textContent).not.toContain('COD-A1');
    expect(m.el.textContent).not.toContain('123.45');
  });

  it('axe, con resultados, con el vehículo y con la ficha abierta', async () => {
    const m = await montar();
    await elegirVehiculoPorDialogo(m.f, m.ctl, m.el);
    peticion(m.ctl, 'busqueda', { configuracionId: 'cf-1' }).flush(
      respuestaDeBusqueda([RES_APLICA, RES_VERIFICAR, RES_SIN_APLICACION, RES_REEMPLAZADA]),
    );
    await asentar(m.f);
    expect(await violacionesAxe(m.el)).toEqual([]);
    boton(m.el, 'Ver la ficha de Pieza de prueba aplica')?.click();
    await asentar(m.f);
    peticion(m.ctl, 'partes/k-1/ficha', { configuracionId: 'cf-1' }).flush(FICHA_A);
    await asentar(m.f);
    expect(await violacionesAxe(capa())).toEqual([]);
  });

  it('Enter con resultados VIEJOS (cambió la página) no abre la ficha vieja: espera a los nuevos', async () => {
    const m = await montar();
    await buscar(m, 'pieza', { ...respuestaDeBusqueda([RES_APLICA]), total: 120 });
    boton(m.el, 'Siguiente')?.click();
    await asentar(m.f);
    const pagina2 = peticion(m.ctl, 'busqueda', { q: 'pieza', pagina: '2' });
    m.campo.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', bubbles: true }));
    await asentar(m.f);
    // La ficha de la parte vieja no se abrió: ni petición ni panel.
    expect(pendientes(m.ctl, 'partes/k-1/ficha')).toEqual([]);
    expect(document.querySelector('.ui-panel-lateral')).toBeNull();
    // Enter pidió de nuevo (la búsqueda vieja queda sin efecto) y abre el primero de la NUEVA respuesta.
    const nueva = peticion(m.ctl, 'busqueda', { q: 'pieza', pagina: '1' });
    nueva.flush({ ...respuestaDeBusqueda([RES_NUEVA]), total: 120 });
    pagina2.flush({ ...respuestaDeBusqueda([RES_APLICA]), total: 120, pagina: 2 });
    await asentar(m.f);
    peticion(m.ctl, 'partes/k-5/ficha').flush(FICHA_A);
    expect(pendientes(m.ctl, 'partes/k-1/ficha')).toEqual([]);
  });

  it('Enter con resultados viejos (cambió el vehículo) no abre la ficha del vehículo anterior', async () => {
    const m = await montar();
    await buscar(m, 'pieza', respuestaDeBusqueda([RES_APLICA]));
    await elegirVehiculoPorDialogo(m.f, m.ctl, m.el);
    const conVehiculo = peticion(m.ctl, 'busqueda', { q: 'pieza', configuracionId: 'cf-1' });
    m.campo.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', bubbles: true }));
    await asentar(m.f);
    expect(pendientes(m.ctl, 'partes/k-1/ficha')).toEqual([]);
    conVehiculo.flush(respuestaDeBusqueda([RES_VERIFICAR]));
    await asentar(m.f);
    const nueva = pendientes(m.ctl, 'busqueda');
    nueva.forEach((q) => q.flush(respuestaDeBusqueda([RES_VERIFICAR])));
    await asentar(m.f);
    // Solo se abre una ficha, y es la de lo nuevo.
    expect(pendientes(m.ctl, 'partes/k-1/ficha')).toEqual([]);
    peticion(m.ctl, 'partes/k-2/ficha').flush(FICHA_A);
  });

  it('el lector: un código nuevo más Enter en milisegundos abre la parte nueva o ninguna, nunca la vieja', async () => {
    const m = await montar();
    m.campo.focus();
    escribir(m.campo, 'CODIGO1');
    m.campo.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', bubbles: true }));
    const primera = peticion(m.ctl, 'busqueda', { q: 'CODIGO1' });
    escribir(m.campo, 'CODIGO2');
    m.campo.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', bubbles: true }));
    const segunda = peticion(m.ctl, 'busqueda', { q: 'CODIGO2' });
    // La respuesta del primer código llega tarde: no abre nada.
    segunda.flush(respuestaDeBusqueda([RES_NUEVA]));
    await asentar(m.f);
    primera.flush(respuestaDeBusqueda([RES_APLICA]));
    await asentar(m.f);
    expect(pendientes(m.ctl, 'partes/k-1/ficha')).toEqual([]);
    peticion(m.ctl, 'partes/k-5/ficha').flush(FICHA_A);
  });

  it('el lector con una respuesta vieja que llega ANTES de la nueva tampoco abre la ficha vieja', async () => {
    const m = await montar();
    escribir(m.campo, 'CODIGO1');
    m.campo.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', bubbles: true }));
    const primera = peticion(m.ctl, 'busqueda', { q: 'CODIGO1' });
    escribir(m.campo, 'CODIGO2');
    m.campo.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', bubbles: true }));
    const segunda = peticion(m.ctl, 'busqueda', { q: 'CODIGO2' });
    primera.flush(respuestaDeBusqueda([RES_APLICA]));
    await asentar(m.f);
    expect(pendientes(m.ctl, 'partes/k-1/ficha')).toEqual([]);
    segunda.flush(respuestaDeBusqueda([]));
    await asentar(m.f);
    expect(pendientes(m.ctl, 'partes/k-1/ficha')).toEqual([]);
    expect(document.querySelector('.ui-panel-lateral')).toBeNull();
  });

  it('DEC-130: con precios, dice la lista y si incluye impuesto; la columna se llama «Disponible»', async () => {
    const m = await montar();
    await buscar(
      m,
      'pieza',
      respuestaDeBusqueda([RES_APLICA], {
        lista: { id: 'l-1', nombre: 'Lista de prueba', moneda: 'MXN', impuestoIncluido: false },
      }),
    );
    expect(m.el.querySelector('[data-lista]')?.textContent).toContain('sin impuesto incluido');
    expect(m.el.textContent).toContain('Disponible');
    expect(m.el.textContent).toContain('Disponible: 5');
  });

  it('una compatibilidad `sinVehiculo` con vehículo en contexto dice «Sin dato», nunca queda en blanco', async () => {
    const m = await montar();
    await elegirVehiculoPorDialogo(m.f, m.ctl, m.el);
    peticion(m.ctl, 'busqueda', { configuracionId: 'cf-1' }).flush(
      respuestaDeBusqueda([RES_SIN_VEHICULO]),
    );
    await asentar(m.f);
    const fila = Array.from(m.el.querySelectorAll('[role="row"]')).find((x) =>
      x.textContent?.includes('COD-X6'),
    );
    expect(fila?.textContent).toContain('Sin dato');
  });

  it('la ficha abierta desde la búsqueda nombra el vehículo en contexto', async () => {
    const m = await montar();
    await elegirVehiculoPorDialogo(m.f, m.ctl, m.el);
    peticion(m.ctl, 'busqueda', { configuracionId: 'cf-1' }).flush(
      respuestaDeBusqueda([RES_APLICA]),
    );
    await asentar(m.f);
    boton(m.el, 'Ver la ficha de Pieza de prueba aplica')?.click();
    await asentar(m.f);
    peticion(m.ctl, 'partes/k-1/ficha', { configuracionId: 'cf-1' }).flush({
      ...FICHA_A,
      compatibilidad: { estado: 'aplica' },
    });
    await asentar(m.f);
    expect(capa().querySelector('[data-vehiculo-evaluado]')?.textContent).toContain(
      'Marca de prueba Modelo de prueba 2020',
    );
  });

  describe('«Ver 50 filas» (IT-491; DEC-255)', () => {
    beforeEach(() => {
      // Con ResizeObserver hay medida: el tamaño apagado depende del alto libre.
      vi.stubGlobal(
        'ResizeObserver',
        class {
          observe(): void {
            return;
          }
          disconnect(): void {
            return;
          }
        },
      );
    });
    afterEach(() => vi.unstubAllGlobals());
    // Contenedor de la tabla con `n` filas de 36 px (encabezado y bordes: 38 px) y su equivalente en filas de 76 px.
    const alto = (n: number) => 38 + n * 36;

    it('AC-IT-491-01: apagado pide las filas de 76 px que caben; encendido, 50, y vuelve a la página 1', async () => {
      const m = await montar();
      TestBed.inject(FilasServicio).ver50.set(false); // diseño 2026-12: encendido por omisión
      const filas = TestBed.inject(FilasServicio);
      filas.ajustarA(alto(15)); // 15 filas de 36 px = 540 px: caben 7 de 76 (nunca más: 7 × 76 = 532).
      escribir(m.campo, 'ddnc 9911');
      await pausa();
      const q = peticion(m.ctl, 'busqueda', { q: 'ddnc 9911', pagina: '1', tamano: '7' });
      q.flush({ ...respuestaDeBusqueda([RES_SIN_VEHICULO]), total: 100 });
      await asentar(m.f);
      expect(m.el.querySelector('[data-resumen]')?.textContent ?? m.el.textContent).toContain(
        '100',
      );
      (m.el.querySelector('[data-ver-50]') as HTMLInputElement).click();
      await asentar(m.f);
      peticion(m.ctl, 'busqueda', { q: 'ddnc 9911', pagina: '1', tamano: '50' }).flush(
        respuestaDeBusqueda([RES_SIN_VEHICULO]),
      );
      await asentar(m.f);
      expect(m.el.querySelector('.contenedor-tabla')!.classList).not.toContain('ajustada');
    });

    it('AC-IT-491-02: al medir otro alto vuelve a pedir; con el mismo tamaño no repite', async () => {
      const m = await montar();
      TestBed.inject(FilasServicio).ver50.set(false); // diseño 2026-12: encendido por omisión
      const filas = TestBed.inject(FilasServicio);
      filas.ajustarA(alto(15));
      escribir(m.campo, 'ddnc 9911');
      await pausa();
      peticion(m.ctl, 'busqueda', { q: 'ddnc 9911', tamano: '7' }).flush(
        respuestaDeBusqueda([RES_SIN_VEHICULO]),
      );
      await asentar(m.f);
      filas.ajustarA(alto(15) + 10); // mismas 7 filas: nada que pedir
      await asentar(m.f);
      m.ctl.expectNone((r) => r.url.endsWith('/busqueda'));
      filas.ajustarA(alto(30)); // 14 filas de 76
      await asentar(m.f);
      peticion(m.ctl, 'busqueda', { q: 'ddnc 9911', pagina: '1', tamano: '14' }).flush(
        respuestaDeBusqueda([RES_SIN_VEHICULO]),
      );
    });

    it('AC-IT-491-03: el interruptor está sobre la tabla y no tiene violaciones de accesibilidad', async () => {
      const m = await montar();
      await buscar(m, 'ddnc 9911', respuestaDeBusqueda([RES_SIN_VEHICULO]));
      expect(m.el.querySelector('[data-controles-partes] [data-ver-50]')).not.toBeNull();
      expect(m.el.textContent).toContain('Ver 50 filas');
      expect(await violacionesAxe(m.el)).toEqual([]);
    });
  });
});
