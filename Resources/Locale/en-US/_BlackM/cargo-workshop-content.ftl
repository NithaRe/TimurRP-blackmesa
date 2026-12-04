# Industrial workshop commodities and equipment.
ent-CargoWorkshopMechanicalScrap = mechanical scrap
    .desc = Sorted mechanical salvage for industrial recovery.

ent-CargoWorkshopElectronicScrap = electronic scrap
    .desc = Discarded electronics containing metal, polymer and recoverable contacts.

ent-CargoWorkshopSpentAccumulator = spent industrial accumulator
    .desc = A depleted industrial accumulator awaiting restoration or disassembly.

ent-CargoWorkshopMetalBlank = metal blank
    .desc = Prepared metal blanks reserved for workshop production.

ent-CargoWorkshopPolymerBlank = polymer blank
    .desc = Prepared polymer blanks reserved for workshop production.

ent-CargoWorkshopContactBlock = contact block
    .desc = Recovered conductive contacts for industrial assembly.

ent-CargoWorkshopCableDrum = industrial cable drum
    .desc = A finished, inspected cable lot packed for a workshop contract.

ent-CargoWorkshopMountingKit = industrial mounting kit
    .desc = A finished kit of mounting hardware and polymer fittings.

ent-CargoWorkshopFilterCartridge = industrial filter cartridge
    .desc = A finished metal-cased polymer filter cartridge.

ent-CargoWorkshopAccumulator = industrial accumulator
    .desc = A tested industrial accumulator packaged as a contract product.

ent-CargoWorkshopDisassembler = industrial disassembler
    .desc = Recovers segregated industrial feedstock from scrap lots.

ent-CargoWorkshopDisassemblerFlatpack = industrial disassembler flatpack
    .desc = A flatpack containing an industrial disassembler.

ent-CargoWorkshopPress = workshop press
    .desc = A stationary press for metal blanks and mounting hardware.

ent-CargoWorkshopPressFlatpack = workshop press flatpack
    .desc = A flatpack containing a workshop press.

ent-CargoWorkshopExtruder = workshop extruder
    .desc = A stationary extruder for polymer blanks and filter cartridges.

ent-CargoWorkshopExtruderFlatpack = workshop extruder flatpack
    .desc = A flatpack containing a workshop extruder.

ent-CargoWorkshopAssemblyBench = industrial assembly bench
    .desc = Assembles cable drums and industrial accumulators.

ent-CargoWorkshopAssemblyBenchFlatpack = industrial assembly bench flatpack
    .desc = A flatpack containing an industrial assembly bench.

ent-CargoWorkshopSeparator = workshop separator
    .desc = Separates silver from complex-owned contact blocks.

ent-CargoWorkshopSeparatorFlatpack = workshop separator flatpack
    .desc = A flatpack containing a workshop separator.

ent-CargoWorkshopPackingStation = contract packing station
    .desc = Seals finished industrial lots into contract shipments.

ent-CargoWorkshopPackingStationFlatpack = contract packing station flatpack
    .desc = A flatpack containing a contract packing station.

ent-CargoWorkshopSorter = workshop sorter
    .desc = A powered sorting module for the industrial conveyor line.

ent-CargoWorkshopSorterFlatpack = workshop sorter flatpack
    .desc = A flatpack containing a workshop sorter.

ent-CargoWorkshopBuffer = workshop buffer
    .desc = A powered temporary holding module for industrial lots.

ent-CargoWorkshopBufferFlatpack = workshop buffer flatpack
    .desc = A flatpack containing a workshop buffer.

ent-CargoWorkshopTerminal = workshop terminal
    .desc = An industrial procurement and contract dispatch terminal.

ent-CargoWorkshopTerminalCircuitboard = workshop terminal board
    .desc = A computer circuit board for a workshop terminal.

ent-CargoWorkshopShipment = sealed industrial shipment
    .desc = A sealed consignment of finished industrial products.

ent-CargoWorkshopSupplyCrate = workshop supply crate
    .desc = A delivery crate for industrial workshop supplies.

ent-CargoWorkshopStarter = workshop starter resource crate
    .desc = Two mechanical scrap lots, two electronic scrap lots and one spent accumulator.

ent-CargoWorkshopMachineBundle = workshop machine bundle
    .desc = Packed workshop machinery, a control lever and six conveyor assemblies.

ent-CargoWorkshopTerminalFlatpack = workshop terminal flatpack
    .desc = A flatpack containing a workshop terminal.

# Recipes.
workshop-recipe-disassemble-mechanical = Disassemble mechanical scrap
    .desc = 1 x mechanical scrap lot -> 8 x metal blank lot, 1 x polymer blank lot; 20 s.
workshop-recipe-disassemble-electronics = Disassemble electronic scrap
    .desc = 1 x electronic scrap lot -> 1 x metal blank lot, 1 x polymer blank lot, 1 x contact block lot; 25 s.
workshop-recipe-disassemble-accumulator = Disassemble spent accumulator
    .desc = 1 x spent industrial accumulator -> 1 x metal blank lot, 1 x contact block lot; 20 s.
workshop-recipe-press-mounting-kit = Press mounting kit
    .desc = 4 x metal blank lot, 1 x polymer blank lot -> 1 x industrial mounting kit; 12 s.
workshop-recipe-extrude-filter-cartridge = Extrude filter cartridge
    .desc = 1 x metal blank lot, 2 x polymer blank lot -> 1 x industrial filter cartridge; 12 s.
workshop-recipe-assemble-cable-drum = Assemble cable drum
    .desc = 1 x metal blank lot, 1 x polymer blank lot, 1 x contact block lot -> 1 x industrial cable drum; 15 s.
workshop-recipe-restore-accumulator = Restore spent accumulator
    .desc = 1 x spent industrial accumulator, 1 x polymer blank lot, 1 x contact block lot -> 1 x industrial accumulator; 30 s.
workshop-recipe-assemble-accumulator = Assemble new accumulator
    .desc = 2 x metal blank lot, 2 x polymer blank lot, 2 x contact block lot -> 1 x industrial accumulator; 45 s.
workshop-recipe-press-metal-blank = Press metal blank
    .desc = 1 steel sheet -> 1 metal blank; 4 s. Cannot be converted back into steel.
workshop-recipe-extrude-polymer-blank = Extrude polymer blank
    .desc = 1 plastic sheet -> 1 polymer blank; 4 s.
workshop-recipe-extrude-plastic = Extrude complex-owned plastic
    .desc = 1 x polymer blank lot -> 1 x plastic; 4 s. Complex-owned feedstock only.
workshop-recipe-separate-silver = Separate complex-owned silver
    .desc = 5 x contact block lot -> 4 x silver; 15 s. Complex-owned feedstock only.

# Commercial orders and consigned processing.
workshop-contract-cable-small = Cable production order
    .desc = Quantity: 32. Payment per unit: 300 credits.
workshop-contract-cable-large = Cable wholesale order
    .desc = Quantity: 96. Payment per unit: 300 credits.
workshop-contract-mounting-small = Mounting hardware production order
    .desc = Quantity: 32. Payment per unit: 230 credits.
workshop-contract-mounting-large = Mounting hardware wholesale order
    .desc = Quantity: 96. Payment per unit: 230 credits.
workshop-contract-filter-small = Filter production order
    .desc = Quantity: 32. Payment per unit: 150 credits.
workshop-contract-filter-large = Filter wholesale order
    .desc = Quantity: 96. Payment per unit: 150 credits.
workshop-contract-accumulator-small = Accumulator production order
    .desc = Quantity: 16. Payment per unit: 650 credits.
workshop-contract-accumulator-large = Accumulator wholesale order
    .desc = Quantity: 48. Payment per unit: 650 credits.
workshop-contract-consigned-cable = Cable production
    .desc = Quantity: 32. Payment per unit: 60 credits. Customer-supplied feedstock; processing payment only.
workshop-contract-consigned-mounting = Mounting kit production
    .desc = Quantity: 24. Payment per unit: 60 credits. Customer-supplied feedstock; processing payment only.
workshop-contract-consigned-accumulator = Accumulator production
    .desc = Quantity: 16. Payment per unit: 120 credits. Customer-supplied feedstock; processing payment only.
