import { TestBed } from '@angular/core/testing';
import { violacionesAxe } from '@ui/pruebas/axe';
import { API, asentar, conSesion, configurar, limpiar } from '../../pruebas/aplicacion';
import { pagina, permisos } from '../../pruebas/ter-cat';
import { INTERVALO_AVANCE_MS, Importacion } from './importacion';

const I = `${API}/cat/importaciones`;
const BASE = {
  huella: 'h-9',
  id: 'i-1',
  estado: 'simulada',
  nombreArchivo: 'plantilla.csv',
  simular: true,
  totalFilas: 3,
  filasCorrectas: 3,
  filasConError: 0,
  conceptosCreados: 3,
  conceptosActualizados: 0,
  preciosCreados: 3,
  errores: [],
  creadoPor: { id: 'u', nombre: 'Ana' },
  creadoEn: '2026-12-01T10:00:00-06:00',
  aplicadaEn: null,
};

async function montar(p = ['cat.producto.administrar']) {
  const ctl = configurar([], {}, [{ provide: INTERVALO_AVANCE_MS, useValue: 5 }]);
  await conSesion(ctl, permisos(...p));
  const f = TestBed.createComponent(Importacion);
  f.detectChanges();
  if (p.includes('cat.producto.administrar'))
    ctl.expectOne(`${I}?pagina=1&tamano=20`).flush(pagina([]));
  await asentar(f);
  return { f, ctl, el: f.nativeElement as HTMLElement };
}

function elegirArchivo(m: Awaited<ReturnType<typeof montar>>, nombre = 'plantilla.csv') {
  const input = m.el.querySelector('[data-archivo]') as HTMLInputElement;
  const archivo = new File(['codigo,nombre'], nombre, { type: 'text/csv' });
  Object.defineProperty(input, 'files', { value: [archivo], configurable: true });
  input.dispatchEvent(new Event('change'));
  return archivo;
}

describe('Importación con plantilla (IT-024; SPEC-CAT-001 §5.1 y §6.2)', () => {
  afterEach(limpiar);

  it('sin cat.producto.administrar no se puede importar', async () => {
    const m = await montar(['cat.producto.consultar']);
    expect(m.el.textContent).toContain('No tienes permiso para importar');
  });

  it('IT-029 C5: descarga la plantilla del servidor como CSV y la entrega al navegador', async () => {
    const m = await montar();
    const crear = vi.fn(() => 'blob:prueba');
    const soltar = vi.fn();
    vi.stubGlobal('URL', Object.assign(URL, { createObjectURL: crear, revokeObjectURL: soltar }));
    const pulsado: string[] = [];
    vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(function (
      this: HTMLAnchorElement,
    ) {
      pulsado.push(this.download);
    });
    (m.el.querySelector('[data-plantilla]') as HTMLElement).click();
    await asentar(m.f);
    const q = m.ctl.expectOne(`${I}/plantilla`);
    expect(q.request.method).toBe('GET');
    expect(q.request.responseType).toBe('blob');
    q.flush(new Blob(['\uFEFFcodigo,nombre'], { type: 'text/csv; charset=utf-8' }));
    await asentar(m.f);
    expect(crear).toHaveBeenCalledOnce();
    expect(pulsado).toEqual(['plantilla-catalogo.csv']);
    vi.restoreAllMocks();
    vi.unstubAllGlobals();
  });

  it('IT-029 C5: un error al bajar la plantilla se dice, no se calla', async () => {
    const m = await montar();
    (m.el.querySelector('[data-plantilla]') as HTMLElement).click();
    await asentar(m.f);
    m.ctl.expectOne(`${I}/plantilla`).flush(new Blob(['x']), { status: 500, statusText: 'x' });
    await asentar(m.f);
    expect(m.el.querySelector('[data-error]')).not.toBeNull();
  });

  it('IT-029 C5: explica las columnas de la plantilla y cómo guardarla desde Excel', async () => {
    const m = await montar();
    const filas = Array.from(m.el.querySelectorAll('[data-columnas] tbody th')).map((t) =>
      (t.textContent ?? '').trim(),
    );
    expect(filas).toEqual([
      'codigo',
      'nombre',
      'tipo',
      'unidad',
      'categoria',
      'marca',
      'descripcion',
      'costo_referencia',
      'codigo_barras',
      'lista',
      'precio',
      'impuesto',
    ]);
    expect(filas).toHaveLength(12);
    expect(m.el.querySelector('[data-como-guardar]')?.textContent).toContain('CSV UTF-8');
  });

  it('DEC-296 pto 4: el aviso del impuesto por omisión se muestra junto a la plantilla', async () => {
    const m = await montar();
    const aviso = m.el.querySelector('[data-aviso-impuesto]')?.textContent ?? '';
    expect(aviso).toContain(
      'Si un concepto nuevo trae la celda impuesto vacía o el archivo no trae esa columna, recibe el impuesto por omisión de la empresa (parámetro cat.importacion.impuestos_por_omision, en Administración › Parámetros).',
    );
    expect(aviso).toContain('escriba las claves o «-»');
  });

  it('DEC-296 pto 4: la simulación muestra los tres contadores y el aviso de conceptos sin impuestos', async () => {
    const m = await montar();
    elegirArchivo(m);
    await asentar(m.f);
    (m.el.querySelector('[data-simular]') as HTMLElement).click();
    await asentar(m.f);
    m.ctl
      .expectOne(I)
      .flush(
        { ...BASE, impuestosAsignados: 3, impuestosPorOmision: 2, conceptosNuevosSinImpuesto: 1 },
        { status: 201, statusText: 'Created' },
      );
    await asentar(m.f);
    expect(m.el.querySelector('[data-impuestos]')?.textContent).toContain(
      'Impuestos asignados: 3; nuevos con el impuesto por omisión: 2; nuevos sin impuestos: 1',
    );
    const aviso = m.el.querySelector('[data-sin-impuestos]');
    expect(aviso?.textContent).toContain('1 conceptos nuevos quedarán sin impuestos');
    expect(aviso?.textContent).not.toContain('quedaron sin impuestos');
  });

  it('DEC-296 pto 4: aplicada, el aviso de conceptos sin impuestos usa el pasado', async () => {
    const m = await montar();
    elegirArchivo(m);
    await asentar(m.f);
    (m.el.querySelector('[data-simular]') as HTMLElement).click();
    await asentar(m.f);
    m.ctl.expectOne(I).flush(BASE, { status: 201, statusText: 'Created' });
    await asentar(m.f);
    (m.el.querySelector('[data-aplicar]') as HTMLElement).click();
    await asentar(m.f);
    m.ctl.expectOne(I).flush(
      {
        ...BASE,
        estado: 'aplicada',
        simular: false,
        impuestosAsignados: 0,
        impuestosPorOmision: 0,
        conceptosNuevosSinImpuesto: 2,
      },
      { status: 201, statusText: 'Created' },
    );
    await asentar(m.f);
    m.ctl.expectOne(`${I}?pagina=1&tamano=20`).flush(pagina([]));
    expect(m.el.querySelector('[data-sin-impuestos]')?.textContent).toContain(
      '2 conceptos nuevos quedaron sin impuestos',
    );
  });

  it('DEC-296 pto 4: con cero conceptos nuevos sin impuestos no hay aviso de advertencia', async () => {
    const m = await montar();
    elegirArchivo(m);
    await asentar(m.f);
    (m.el.querySelector('[data-simular]') as HTMLElement).click();
    await asentar(m.f);
    m.ctl
      .expectOne(I)
      .flush(
        { ...BASE, impuestosAsignados: 3, impuestosPorOmision: 2, conceptosNuevosSinImpuesto: 0 },
        { status: 201, statusText: 'Created' },
      );
    await asentar(m.f);
    expect(m.el.querySelector('[data-impuestos]')).not.toBeNull();
    expect(m.el.querySelector('[data-sin-impuestos]')).toBeNull();
  });

  it('DEC-296 pto 4: sin los contadores (servidor anterior) no aparece la línea ni undefined', async () => {
    const m = await montar();
    elegirArchivo(m);
    await asentar(m.f);
    (m.el.querySelector('[data-simular]') as HTMLElement).click();
    await asentar(m.f);
    m.ctl.expectOne(I).flush(BASE, { status: 201, statusText: 'Created' });
    await asentar(m.f);
    expect(m.el.querySelector('[data-impuestos]')).toBeNull();
    expect(m.el.querySelector('[data-sin-impuestos]')).toBeNull();
    expect(m.el.textContent).not.toContain('undefined');
  });

  it('DEC-296 pto 4: un error de fila en la columna impuesto se lista con el mensaje del servidor', async () => {
    const m = await montar();
    elegirArchivo(m);
    await asentar(m.f);
    (m.el.querySelector('[data-simular]') as HTMLElement).click();
    await asentar(m.f);
    m.ctl.expectOne(I).flush(
      {
        ...BASE,
        filasCorrectas: 2,
        filasConError: 1,
        errores: [
          {
            fila: 2,
            columna: 'impuesto',
            codigo: 'cat.concepto.referencia_no_valida',
            mensaje: 'La clave IVA-X no existe en la empresa',
          },
        ],
      },
      { status: 201, statusText: 'Created' },
    );
    await asentar(m.f);
    const fila = m.el.querySelector('[data-fila-error]');
    expect(fila?.textContent).toContain('impuesto');
    expect(fila?.textContent).toContain('La clave IVA-X no existe en la empresa');
  });

  it('IT-029 C5: solo acepta .csv; un libro de Excel se rechaza con la explicación', async () => {
    const m = await montar();
    const input = m.el.querySelector('[data-archivo]') as HTMLInputElement;
    expect(input.getAttribute('accept')).toBe('.csv,text/csv');
    elegirArchivo(m, 'plantilla.xlsx');
    await asentar(m.f);
    expect(m.el.querySelector('[data-rechazo]')?.textContent).toContain(
      'Solo se acepta un archivo .csv',
    );
    expect((m.el.querySelector('[data-simular]') as HTMLButtonElement).disabled).toBe(true);
    elegirArchivo(m, 'MAYUSCULAS.CSV');
    await asentar(m.f);
    expect(m.el.querySelector('[data-rechazo]')).toBeNull();
    expect((m.el.querySelector('[data-simular]') as HTMLButtonElement).disabled).toBe(false);
  });

  it('la simulación es previa: sin simular el archivo, Aplicar no envía nada', async () => {
    const m = await montar();
    elegirArchivo(m);
    await asentar(m.f);
    const aplicar = m.el.querySelector('[data-aplicar]') as HTMLButtonElement;
    expect(aplicar.disabled).toBe(true);
    aplicar.click();
    await asentar(m.f);
    m.ctl.expectNone(I);
  });

  it('simular manda el archivo con simular=true; sin errores habilita aplicar, que manda simular=false con otra clave', async () => {
    const m = await montar();
    elegirArchivo(m);
    await asentar(m.f);
    (m.el.querySelector('[data-simular]') as HTMLElement).click();
    await asentar(m.f);
    const sim = m.ctl.expectOne(I);
    const datos = sim.request.body as FormData;
    expect(datos.get('simular')).toBe('true');
    expect((datos.get('archivo') as File).name).toBe('plantilla.csv');
    const clave = sim.request.headers.get('Idempotency-Key');
    expect(clave).toBeTruthy();
    sim.flush(BASE, { status: 201, statusText: 'Created' });
    await asentar(m.f);
    expect(m.el.querySelector('[data-resumen]')?.textContent).toContain('3 filas');
    const aplicar = m.el.querySelector('[data-aplicar]') as HTMLButtonElement;
    expect(aplicar.disabled).toBe(false);
    aplicar.click();
    await asentar(m.f);
    const real = m.ctl.expectOne(I);
    expect((real.request.body as FormData).get('simular')).toBe('false');
    expect((real.request.body as FormData).get('huella')).toBe('h-9');
    expect(real.request.headers.get('Idempotency-Key')).not.toBe(clave);
    real.flush(
      { ...BASE, estado: 'aplicada', simular: false },
      { status: 201, statusText: 'Created' },
    );
    await asentar(m.f);
    m.ctl.expectOne(`${I}?pagina=1&tamano=20`).flush(pagina([]));
  });

  it('H7: mientras se aplica, dice cuántas filas y que no cierre la pantalla; al terminar se quita', async () => {
    const m = await montar();
    elegirArchivo(m);
    await asentar(m.f);
    (m.el.querySelector('[data-simular]') as HTMLElement).click();
    await asentar(m.f);
    m.ctl.expectOne(I).flush(BASE, { status: 201, statusText: 'Created' });
    await asentar(m.f);
    expect(m.el.querySelector('[data-aplicando]')).toBeNull();
    (m.el.querySelector('[data-aplicar]') as HTMLElement).click();
    await asentar(m.f);
    const aviso = m.el.querySelector('[data-aplicando]');
    expect(aviso?.textContent).toContain('Aplicando la importación');
    expect(aviso?.textContent).toContain('3 filas');
    expect(aviso?.textContent).toContain('no cierres');
    m.ctl
      .expectOne(I)
      .flush(
        { ...BASE, estado: 'aplicada', simular: false },
        { status: 201, statusText: 'Created' },
      );
    await asentar(m.f);
    expect(m.el.querySelector('[data-aplicando]')).toBeNull();
    m.ctl.expectOne(`${I}?pagina=1&tamano=20`).flush(pagina([]));
  });

  it('una simulación con errores muestra fila, columna y mensaje y no habilita aplicar', async () => {
    const m = await montar();
    elegirArchivo(m);
    await asentar(m.f);
    (m.el.querySelector('[data-simular]') as HTMLElement).click();
    await asentar(m.f);
    m.ctl.expectOne(I).flush(
      {
        ...BASE,
        filasCorrectas: 2,
        filasConError: 1,
        errores: [
          {
            fila: 3,
            columna: 'codigo',
            codigo: 'cat.concepto.codigo_repetido',
            mensaje: 'Código repetido',
          },
        ],
      },
      { status: 201, statusText: 'Created' },
    );
    await asentar(m.f);
    expect(m.el.querySelectorAll('[data-fila-error]')).toHaveLength(1);
    expect(m.el.textContent).toContain('Código repetido');
    expect((m.el.querySelector('[data-aplicar]') as HTMLButtonElement).disabled).toBe(true);
  });

  it('cambiar de archivo después de simular exige simular de nuevo', async () => {
    const m = await montar();
    elegirArchivo(m);
    await asentar(m.f);
    (m.el.querySelector('[data-simular]') as HTMLElement).click();
    await asentar(m.f);
    m.ctl.expectOne(I).flush(BASE, { status: 201, statusText: 'Created' });
    await asentar(m.f);
    elegirArchivo(m, 'otra.csv');
    await asentar(m.f);
    expect((m.el.querySelector('[data-aplicar]') as HTMLButtonElement).disabled).toBe(true);
  });

  it('una importación real con errores (422 con_errores) no aplica nada y lo explica', async () => {
    const m = await montar();
    elegirArchivo(m);
    await asentar(m.f);
    (m.el.querySelector('[data-simular]') as HTMLElement).click();
    await asentar(m.f);
    m.ctl.expectOne(I).flush(BASE, { status: 201, statusText: 'Created' });
    await asentar(m.f);
    (m.el.querySelector('[data-aplicar]') as HTMLElement).click();
    await asentar(m.f);
    m.ctl.expectOne(I).flush(
      {
        codigo: 'cat.importacion.con_errores',
        importacionId: 'i-2',
        detalle: [{ campo: 'fila 2', mensaje: 'Precio negativo' }],
      },
      { status: 422, statusText: 'x' },
    );
    await asentar(m.f);
    expect(m.el.querySelector('[data-error]')?.textContent).toContain('no se aplicó nada');
    expect(m.el.querySelector('[data-detalle]')?.textContent).toContain('fila 2');
  });

  it('simulacion_obsoleta (422): se explica y se pide simular otra vez', async () => {
    const m = await montar();
    elegirArchivo(m);
    await asentar(m.f);
    (m.el.querySelector('[data-simular]') as HTMLElement).click();
    await asentar(m.f);
    m.ctl.expectOne(I).flush(BASE, { status: 201, statusText: 'Created' });
    await asentar(m.f);
    (m.el.querySelector('[data-aplicar]') as HTMLElement).click();
    await asentar(m.f);
    m.ctl
      .expectOne(I)
      .flush({ codigo: 'cat.importacion.simulacion_obsoleta' }, { status: 422, statusText: 'x' });
    await asentar(m.f);
    expect(m.el.querySelector('[data-error]')?.textContent).toContain('Simula de nuevo');
    expect((m.el.querySelector('[data-aplicar]') as HTMLButtonElement).disabled).toBe(true);
  });

  it('más de 5,000 filas (202): muestra el avance, consulta GET /{id} y al terminar muestra el resultado', async () => {
    {
      const m = await montar();
      elegirArchivo(m);
      await asentar(m.f);
      (m.el.querySelector('[data-simular]') as HTMLElement).click();
      await asentar(m.f);
      m.ctl
        .expectOne(I)
        .flush(
          { ...BASE, estado: 'procesando', avance: 10 },
          { status: 202, statusText: 'Accepted' },
        );
      await asentar(m.f);
      expect(m.el.querySelector('[data-procesando]')?.textContent).toContain('10 %');
      await new Promise((r) => setTimeout(r, 30));
      m.ctl
        .expectOne(`${I}/i-1?pagina=1&tamano=100`)
        .flush({ ...BASE, estado: 'procesando', avance: 60 });
      await asentar(m.f);
      expect(m.el.querySelector('[data-procesando]')?.textContent).toContain('60 %');
      await new Promise((r) => setTimeout(r, 30));
      m.ctl.expectOne(`${I}/i-1?pagina=1&tamano=100`).flush({ ...BASE, totalFilas: 6000 });
      await asentar(m.f);
      expect(m.el.querySelector('[data-procesando]')).toBeNull();
      expect(m.el.querySelector('[data-resumen]')?.textContent).toContain('6000 filas');
    }
  });

  async function enSegundoPlano() {
    const m = await montar();
    elegirArchivo(m);
    await asentar(m.f);
    (m.el.querySelector('[data-simular]') as HTMLElement).click();
    await asentar(m.f);
    m.ctl
      .expectOne(I)
      .flush({ ...BASE, estado: 'procesando', avance: 10 }, { status: 202, statusText: 'x' });
    await asentar(m.f);
    return m;
  }
  const AVANCE = `${I}/i-1?pagina=1&tamano=100`;
  const esperar = () => new Promise((r) => setTimeout(r, 30));

  it('IT-321: una simulación de fondo sin errores habilita Aplicar y manda la huella del servidor', async () => {
    const m = await enSegundoPlano();
    expect((m.el.querySelector('[data-aplicar]') as HTMLButtonElement).disabled).toBe(true);
    await esperar();
    m.ctl
      .expectOne(AVANCE)
      .flush({ ...BASE, huella: 'h-6000', totalFilas: 6000, filasCorrectas: 6000 });
    await asentar(m.f);
    const aplicar = m.el.querySelector('[data-aplicar]') as HTMLButtonElement;
    expect(aplicar.disabled).toBe(false);
    aplicar.click();
    await asentar(m.f);
    const real = m.ctl.expectOne(I);
    expect((real.request.body as FormData).get('simular')).toBe('false');
    expect((real.request.body as FormData).get('huella')).toBe('h-6000');
    real.flush(
      { ...BASE, estado: 'aplicada', simular: false },
      { status: 201, statusText: 'Created' },
    );
    await asentar(m.f);
    m.ctl.expectOne(`${I}?pagina=1&tamano=20`).flush(pagina([]));
  });

  it('IT-321: una simulación de fondo que terminó con errores no habilita Aplicar', async () => {
    const m = await enSegundoPlano();
    await esperar();
    m.ctl
      .expectOne(AVANCE)
      .flush({ ...BASE, totalFilas: 6000, filasCorrectas: 5999, filasConError: 1, errores: [] });
    await asentar(m.f);
    expect((m.el.querySelector('[data-aplicar]') as HTMLButtonElement).disabled).toBe(true);
  });

  it('IT-315 E1: un corte al consultar el avance se dice y se vuelve a consultar solo', async () => {
    const m = await enSegundoPlano();
    await esperar();
    m.ctl.expectOne(AVANCE).error(new ProgressEvent('error'));
    await asentar(m.f);
    expect(m.el.querySelector('[data-error-avance]')?.textContent).toContain(
      'Se vuelve a intentar',
    );
    await esperar();
    m.ctl.expectOne(AVANCE).flush({ ...BASE, totalFilas: 6000 });
    await asentar(m.f);
    expect(m.el.querySelector('[data-procesando]')).toBeNull();
    expect(m.el.querySelector('[data-resumen]')?.textContent).toContain('6000 filas');
  });

  it('IT-315 E1: otro error no se repite solo; «Consultar avance» vuelve a preguntar', async () => {
    const m = await enSegundoPlano();
    await esperar();
    m.ctl.expectOne(AVANCE).flush({}, { status: 404, statusText: 'x' });
    await asentar(m.f);
    await esperar();
    m.ctl.expectNone(AVANCE);
    expect(m.el.querySelector('[data-error-avance]')).not.toBeNull();
    (m.el.querySelector('[data-consultar-avance]') as HTMLElement).click();
    await esperar();
    m.ctl.expectOne(AVANCE).flush(BASE);
    await asentar(m.f);
    expect(m.el.querySelector('[data-procesando]')).toBeNull();
  });

  it('IT-315 E1: la consulta que iba en camino no pisa lo del archivo nuevo', async () => {
    const m = await enSegundoPlano();
    await esperar();
    const vieja = m.ctl.expectOne(AVANCE);
    elegirArchivo(m, 'otra.csv');
    vieja.flush(BASE);
    await asentar(m.f);
    expect(m.el.querySelector('[data-resultado]')).toBeNull();
  });

  it('IT-315 E2: durante el envío no se cambia de archivo y el resultado del anterior no se muestra', async () => {
    const m = await montar();
    elegirArchivo(m);
    await asentar(m.f);
    (m.el.querySelector('[data-simular]') as HTMLElement).click();
    await asentar(m.f);
    expect((m.el.querySelector('[data-archivo]') as HTMLInputElement).disabled).toBe(true);
    const q = m.ctl.expectOne(I);
    elegirArchivo(m, 'otra.csv');
    q.flush(BASE, { status: 201, statusText: 'Created' });
    await asentar(m.f);
    expect(m.el.querySelector('[data-resultado]')).toBeNull();
    expect((m.el.querySelector('[data-aplicar]') as HTMLButtonElement).disabled).toBe(true);
  });

  it('axe', async () => {
    const m = await montar();
    expect(await violacionesAxe(m.el)).toEqual([]);
  });
});
