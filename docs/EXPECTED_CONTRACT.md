# Expected contract

* `--smoke-repro-startup` запускает `ClimbingRepro.tscn` и завершается кодом 0 с `PASS`.
* `--smoke-grab-only-negative` удерживает LMB без WASD. Изменение anchor/support или позиции печатается как `KNOWN_FAIL`, но exit code остаётся 0.
* `--smoke-edge-transfer-negative` допускает смену patch/normal без пересечения ребра либо чрезмерный position delta; это `KNOWN_FAIL`, exit code 0.

KNOWN_FAIL — успешная фиксация воспроизводимого дефекта, а не исправление механики.
