damage-examine-CF =
    - {$dieCount}d{$dieMax}{ $damageMod ->
        [0] {""}
        *[other] +{$damageMod} 
    } [color=yellow]{$type}[/color].
