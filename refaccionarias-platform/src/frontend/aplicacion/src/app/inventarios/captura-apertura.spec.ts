import { TestBed } from '@angular/core/testing';
import { CapturaServicio, SesionServicio } from '@nucleo';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  API,
  asentar,
  boton,
  capa,
  conSesion,
  configurar,
  limpiar,
  responderPermisos,
  respuestaDeInicio,
} from '../../pruebas/aplicacion';
import { INV, responderAlmacenes } from '../../pruebas/inv';
import { permisos } from '../../pruebas/ter-cat';
import { Apertura } from './apertura';

const resultado = (extra: object = {}) => ({
  id: 'ap-1',
  estado: 'simulada',
  almacenId: 'al-1',
  totalFilas: 2,
  filasCorrectas: 2,
  filasConError: 0,
  movimientosCreados: 0,
  errores: [],
  creadoPor: { id: 'u-1', nombre: 'Usuaria de prueba' },
  creadoEn: '2026-12-01T10:00:00-06:00',
  ...extra,
});

async function montar() {
  const ctl = configurar();
  await conSesion(ctl, permisos('inv.movimiento.registrar', 'cat.costo.consultar'));
  const f = TestBed.createComponent(Apertura);
  f.detectChanges();
  responderAlmacenes(ctl);
  await asentar(f);
  const el = f.nativeElement as HTMLElement;
  (el.querySelector('ui-selector [role="combobox"]') as HTMLElement).click();
  await asentar(f);
  (capa().querySelector('[role="option"]') as HTMLElement).click();
  await asentar(f);
  return { f, ctl, el };
}
type Montaje = Awaited<ReturnType<typeof montar>>;

const $ = <T extends HTMLElement>(m: Montaje, selector: string) =>
  m.el.querySelector(selector) as T;

async function pulsar(m: Montaje, selector: string) {
  $<HTMLButtonElement>(m, selector).click();
  await asentar(m.f);
}

async function escribir(m: Montaje, linea: number, campo: string, texto: string) {
  const i = $<HTMLInputElement>(m, `[data-linea="${linea}"] [data-campo="${campo}"] input`);
  i.value = texto;
  i.dispatchEvent(new Event('input'));
  await asentar(m.f);
}

async function capturar(m: Montaje, lineas: readonly (readonly [string, string, string])[]) {
  for (const [n, [codigo, cant, costo]] of lineas.entries()) {
    await pulsar(m, '[data-agregar-linea]');
    await escribir(m, n + 1, 'codigo', codigo);
    await escribir(m, n + 1, 'cantidad', cant);
    await escribir(m, n + 1, 'costo', costo);
  }
}

function leer(archivo: Blob): Promise<string> {
  return new Promise((ok) => {
    const lector = new FileReader();
    lector.onload = () => ok(String(lector.result));
    lector.readAsText(archivo);
  });
}

async function simulada(m: Montaje) {
  await capturar(m, [['PRB-1', '2', '10']]);
  await pulsar(m, '[data-simular-captura]');
  m.ctl.expectOne(`${INV}/aperturas`).flush(resultado({ huella: 'h-1' }));
  await asentar(m.f);
}

const PERMISOS = ['inv.movimiento.registrar', 'cat.costo.consultar'];

/** Otra persona inicia sesión sin cerrar la pantalla. */
async function entraOtraPersona(m: Montaje) {
  const p = TestBed.inject(SesionServicio).iniciar('otra', 'secreta-123');
  m.ctl.expectOne(`${API}/core/sesiones`).flush({ ...respuestaDeInicio(2), usuarioId: 'u2' });
  await p;
  responderPermisos(m.ctl, permisos(...PERMISOS));
  await asentar(m.f);
  m.ctl.match(() => true);
}

describe('Existencia inicial capturada a mano (IT-080; SPEC-INV-001 §5.1, DEC-129 punto 5)', () => {
  afterEach(limpiar);

  it('arma el CSV de la plantilla con lo escrito, sin sumar ni redondear, y lo simula', async () => {
    const m = await montar();
    await capturar(m, [
      ['PRB-1', '0.1', '10.5'],
      ['PRB,"2"', '0.2', '0.0001'],
    ]);
    await pulsar(m, '[data-simular-captura]');
    const s = m.ctl.expectOne(`${INV}/aperturas`);
    const cuerpo = s.request.body as FormData;
    expect(cuerpo.get('almacenId')).toBe('al-1');
    expect(cuerpo.get('simular')).toBe('true');
    expect(cuerpo.get('huella')).toBeNull();
    expect(s.request.headers.get('Idempotency-Key')).toBeTruthy();
    expect(await leer(cuerpo.get('archivo') as Blob)).toBe(
      'codigo,cantidad,costo_unitario\r\nPRB-1,0.1,10.5\r\n"PRB,""2""",0.2,0.0001\r\n',
    );
    s.flush(resultado({ huella: 'h-1' }));
    await asentar(m.f);
    expect($<HTMLButtonElement>(m, '[data-aplicar]').disabled).toBe(false);
  });

  it('«1,5», cero, vacío o sin código no se envían y el error queda en su campo', async () => {
    const m = await montar();
    await capturar(m, [
      ['PRB-1', '1,5', '1,000'],
      ['', '0', ''],
    ]);
    await pulsar(m, '[data-simular-captura]');
    m.ctl.expectNone(`${INV}/aperturas`);
    const linea = (n: number) => $(m, `[data-linea="${n}"]`).textContent ?? '';
    expect(linea(1)).toContain('punto decimal');
    expect(linea(2)).toContain('Escribe el código');
    expect(linea(2)).toContain('mayor que cero');
    expect(linea(2)).toContain('Escribe el costo unitario');
  });

  it('sin líneas no hay qué simular', async () => {
    const m = await montar();
    expect(m.el.querySelector('[data-simular-captura]')).toBeNull();
  });

  it('editar o quitar una línea descarta la simulación', async () => {
    const m = await montar();
    await simulada(m);
    await escribir(m, 1, 'cantidad', '3');
    expect($<HTMLButtonElement>(m, '[data-aplicar]').disabled).toBe(true);
    await pulsar(m, '[data-simular-captura]');
    m.ctl.expectOne(`${INV}/aperturas`).flush(resultado({ huella: 'h-2' }));
    await asentar(m.f);
    await pulsar(m, '[data-quitar-linea]');
    expect($<HTMLButtonElement>(m, '[data-aplicar]').disabled).toBe(true);
    expect($<HTMLButtonElement>(m, '[data-simular]').disabled).toBe(true);
    expect(document.activeElement).toBe($(m, '[data-agregar-linea]'));
  });

  it('el error del servidor nombra la línea capturada (fila 2 del CSV es la línea 1)', async () => {
    const m = await montar();
    await capturar(m, [['PRB-1', '2', '10']]);
    await pulsar(m, '[data-simular-captura]');
    m.ctl.expectOne(`${INV}/aperturas`).flush(
      resultado({
        filasConError: 1,
        errores: [{ fila: 2, columna: 'codigo', codigo: 'BR-CAT-005', mensaje: 'No existe' }],
      }),
    );
    await asentar(m.f);
    const celdas = Array.from(m.el.querySelectorAll('[data-fila-error] td'), (c) => c.textContent);
    expect(celdas).toEqual(['1', 'codigo', 'No existe']);
  });

  it('si otra persona ya metió el producto, se dice y lo capturado se conserva', async () => {
    const m = await montar();
    await simulada(m);
    await pulsar(m, '[data-aplicar]');
    m.ctl
      .expectOne(`${INV}/aperturas`)
      .flush({ codigo: 'inv.apertura.concepto_con_movimientos' }, { status: 422, statusText: 'x' });
    await asentar(m.f);
    expect($(m, '[data-error]').textContent).toContain('sin movimientos en ese almacén');
    expect($<HTMLInputElement>(m, '[data-linea="1"] [data-campo="codigo"] input').value).toBe(
      'PRB-1',
    );
  });

  it('respuesta perdida al aplicar: se congela y se repite igual, con la misma clave', async () => {
    const m = await montar();
    await simulada(m);
    await pulsar(m, '[data-aplicar]');
    const primero = m.ctl.expectOne(`${INV}/aperturas`);
    primero.error(new ProgressEvent('error'));
    await asentar(m.f);
    expect(m.el.querySelector('[data-por-confirmar]')).not.toBeNull();
    for (const s of ['[data-aplicar]', '[data-simular]', '[data-simular-captura]']) {
      expect($<HTMLButtonElement>(m, s).disabled, s).toBe(true);
    }
    expect($<HTMLInputElement>(m, '[data-linea="1"] [data-campo="codigo"] input').disabled).toBe(
      true,
    );
    expect($<HTMLInputElement>(m, '[data-archivo]').disabled).toBe(true);
    expect(TestBed.inject(CapturaServicio).hay()).toBe(true);
    await pulsar(m, '[data-reintentar]');
    const segundo = m.ctl.expectOne(`${INV}/aperturas`);
    expect(segundo.request.headers.get('Idempotency-Key')).toBe(
      primero.request.headers.get('Idempotency-Key'),
    );
    const antes = primero.request.body as FormData;
    const despues = segundo.request.body as FormData;
    for (const campo of ['almacenId', 'simular', 'huella']) {
      expect(despues.get(campo), campo).toBe(antes.get(campo));
    }
    expect(despues.get('huella')).toBe('h-1');
    expect(await leer(despues.get('archivo') as Blob)).toBe(
      'codigo,cantidad,costo_unitario\r\nPRB-1,2,10\r\n',
    );
    segundo.flush(resultado({ estado: 'aplicada', movimientosCreados: 1 }));
    await asentar(m.f);
    expect(m.el.textContent).toContain('Existencia inicial aplicada');
    expect(m.el.querySelector('[data-linea]')).toBeNull();
    expect(TestBed.inject(CapturaServicio).hay()).toBe(false);
  });

  it('teclado: la línea nueva recibe el foco; axe con líneas y errores', async () => {
    const m = await montar();
    await pulsar(m, '[data-agregar-linea]');
    expect(document.activeElement).toBe($(m, '[data-linea="1"] [data-campo="codigo"] input'));
    await pulsar(m, '[data-simular-captura]');
    expect(boton(m.el, 'Simular líneas')).not.toBeNull();
    expect(await violacionesAxe(m.el)).toEqual([]);
  });

  it('agregar una línea después de simular descarta la simulación', async () => {
    const m = await montar();
    await simulada(m);
    await pulsar(m, '[data-agregar-linea]');
    expect($<HTMLButtonElement>(m, '[data-aplicar]').disabled).toBe(true);
    expect($<HTMLButtonElement>(m, '[data-simular]').disabled).toBe(true);
  });

  it('lo capturado y simulado no pasa a otra persona que inicia sesión', async () => {
    const m = await montar();
    await simulada(m);
    await entraOtraPersona(m);
    expect(m.el.querySelector('[data-linea]')).toBeNull();
    expect(m.el.querySelector('[data-resultado]')).toBeNull();
    expect($<HTMLButtonElement>(m, '[data-simular]').disabled).toBe(true);
    expect($<HTMLButtonElement>(m, '[data-aplicar]').disabled).toBe(true);
  });

  it('la respuesta de una simulación de la persona anterior se ignora', async () => {
    const m = await montar();
    await capturar(m, [['PRB-1', '2', '10']]);
    await pulsar(m, '[data-simular-captura]');
    const s = m.ctl.expectOne(`${INV}/aperturas`);
    await entraOtraPersona(m);
    s.flush(resultado({ huella: 'h-1' }));
    await asentar(m.f);
    expect(m.el.querySelector('[data-resultado]')).toBeNull();
  });

  it('mientras se simula, el selector de archivo está bloqueado', async () => {
    const m = await montar();
    await capturar(m, [['PRB-1', '2', '10']]);
    await pulsar(m, '[data-simular-captura]');
    expect($<HTMLInputElement>(m, '[data-archivo]').disabled).toBe(true);
    m.ctl.expectOne(`${INV}/aperturas`).flush(resultado({ huella: 'h-1' }));
    await asentar(m.f);
    expect($<HTMLInputElement>(m, '[data-archivo]').disabled).toBe(false);
  });

  it('teclado: Enter en un campo simula y el foco vuelve a él', async () => {
    const m = await montar();
    await capturar(m, [['PRB-1', '2', '10']]);
    for (const [selector, tecla] of [
      ['[data-linea="1"] [data-campo="costo"] input', true],
      ['[data-simular-captura]', false],
    ] as const) {
      const origen = $<HTMLElement>(m, selector);
      origen.focus();
      if (tecla)
        origen.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', bubbles: true }));
      else origen.click();
      await asentar(m.f);
      // El navegador quita el foco a lo que se deshabilita; jsdom no.
      origen.blur();
      m.ctl.expectOne(`${INV}/aperturas`).flush(resultado({ huella: 'h-1' }));
      await asentar(m.f);
      expect(document.activeElement, selector).toBe(origen);
    }
  });
});
