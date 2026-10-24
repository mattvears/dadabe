# PLR View

```mermaid
flowchart TB
  L_C("Em")
  L_F("Am")
  L_G("Bm")
  R_C(("Am"))
  R_F(("Dm"))
  R_G(("Em"))
  P_C(["Cm"])
  P_F(["Fm"])
  P_G(["Gm"])

  C-->F
  F-->G
  C-.-L_C
  F-.-L_F
  G-.-L_G
  C-..-R_C
  F-..-R_F
  G-..-R_G
  C-...-P_C
  F-...-P_F
  G-...-P_G
```
