using System;
using System.Collections.Generic;

namespace SystemVerilogCore.Verilog
{
    /// <summary>
    /// The default system task / function tables of a project.
    /// </summary>
    public static class SystemTaskCatalog
    {
        public static Dictionary<string, Func<WordScanner, NameSpace, Statements.SystemTask.SystemTask>?> CreateSystemTaskParsers()
        {
            return new Dictionary<string, Func<WordScanner, NameSpace, Statements.SystemTask.SystemTask>?>
            {
                // Display task
                {"$display",null },
                {"$strobe",null },
                {"$displayb",null },
                {"$strobeb",null },
                {"$displayh",null },
                {"$strobeh",null },
                {"$displayo",null },
                {"$strobeo", null },
                {"$monitor", null },
                {"$write", null },
                {"$monitorb", null },
                {"$writeb", null },
                {"$monitorh", null },
                {"$writeh", null },
                {"$monitoro", null },
                {"$writeo", null },
                {"$monitoroff", null },
                {"$monitoron", null },
                // File I/O tasks
                {"$fclose", null },
                {"$fdisplay", null },
                {"$fstrobe", null } ,
                {"$fdisplayb", null },
                {"$fstrobeb", null },
                {"$fdisplayh", null },
                {"$fstrobeh", null },
                {"$fdisplayo", null },
                {"$fstrobeo", null },
                {"$ungetc", null },
                {"$fflush", null },
                {"$fmonitor", null },
                {"$fwrite", null },
                {"$fmonitorb", null },
                {"$fwriteb", null },
                {"$fmonitorh", null },
                {"$fwriteh", null },
                {"$fmonitoro", null },
                {"$fwriteo", null },
                {"$readmemb", null },
                {"$readmemh", null },
                {"$swrite", null },
                {"$swriteb", null },
                {"$swriteo", null },
                {"$swriteh", null } ,
                {"$sdf_annotate", null } ,
                // Timescale tasks
                {"$printtimescale", null },
                {"$timeformat", null },
                // Simulation control tasks
                {"$finish", null },
                {"$stop", null },
                // PLA modeling tasks
                {"$async$and$array", null },
                {"$async$and$plane", null },
                {"$async$nand$array", null },
                {"$async$nand$plane", null },
                {"$async$or$array", null },
                {"$async$or$plane", null },
                {"$async$nor$array", null },
                {"$async$nor$plane", null },
                {"$sync$and$array", null },
                {"$sync$and$plane", null },
                {"$sync$nand$array", null },
                {"$sync$nand$plane", null },
                {"$sync$or$array", null },
                {"$sync$or$plane", null },
                {"$sync$nor$array", null },
                {"$sync$nor$plane", null },
                // Stochastic analysis tasks
                {"$q_initialize", null },
                {"$q_add", null },
                {"$q_remove", null },
                {"$q_full", null },
                {"$q_exam", null },

                // Dump
                {"$dumpfile", (word,nameSpace) =>{ return Statements.SystemTask.SystemTask.ParseCreate(word,nameSpace); } },
                {"$dumpall",null },
                {"$dumpoff",null },
                {"$dumpon",null },
                {"$dumpvars", (word,nameSpace) =>{ return Statements.SystemTask.SkipArguments.ParseCreate(word,nameSpace); }  },
                {"$dumpflush",null },
                {"$dumplimit",null },

                // Elaboration system tasks
                {"$fatal",null },
                {"$error",null },
                {"$warning",null },
                {"$info",null },

                // SystemVerilog
                // Simulation control tasks (20.2)
                {"$exit",null },
                // Assertion control tasks (20.12)
                {"$asserton",null },
                {"$assertoff",null },
                {"$assertkill",null },
                {"$assertcontrol",null },
                {"$assertpasson",null },
                {"$assertpassoff",null },
                {"$assertfailon",null },
                {"$assertfailoff",null },
                {"$assertnonvacuouson",null },
                {"$assertvacuousoff",null },

                // Command line input
                {"$test$plusargs",null },
                {"$value$plusargs",null },

                // Miscellaneous tasks and functions (20.18)
                {"$system",null },

                // Formatting data to a string (21.3.3)
                {"$sformat",null },

                // File I/O tasks / functions usable as statements (21.3)
                // ($fread / $fgets / $fscanf / $sscanf / $fpos / $ftell / etc.
                //  are also registered in SystemFunctions for expression use; they
                //  need a task entry as well when called as a statement.)
                {"$fread",null },
                {"$fgets",null },
                {"$fscanf",null },
                {"$sscanf",null },
                {"$fgetc",null },
                {"$fpos",null },
                {"$ftell",null },
                {"$ferror",null },
                {"$rewind",null },
                {"$fseek",null },
                {"$fopen",null },

                // VCD dump ports tasks (21.7)
                {"$dumpports",null },
                {"$dumpportslimit",null },
                {"$dumpportsoff",null },
                {"$dumpportson",null },
                {"$dumpportsflush",null },
                {"$dumpportsall",null },

                // Cast task (6.24.2)
                {"$cast",null },

                // Coverage control tasks (20.14)
                // ($coverage_control / $coverage_get / $coverage_save etc. are
                //  registered in SystemFunctions for expression use; a statement
                //  position call such as `$coverage_control(...)` as a task needs a
                //  task entry as well.)
                {"$coverage_control",null },
                {"$coverage_get_max",null },
                {"$coverage_get",null },
                {"$coverage_merge",null },
                {"$coverage_save",null },
                {"$get_coverage",null },
                {"$set_coverage_db_name",null },
                {"$load_coverage_db",null },
            };
        }

        public static Dictionary<string, Func<DataObjects.Variables.Variable, WordScanner>?> CreateSystemFunctions()
        {
            return new Dictionary<string, Func<DataObjects.Variables.Variable, WordScanner>?>
            {
                {"$sformat", null },
                {"$ferror", null },
                {"$rewind", null },
                {"$fseek", null },
                {"$fread", null },
                {"$ftell", null } ,
                {"$sscanf", null } ,
                {"$fscanf", null },
                {"$fgetc", null },
                {"$fgets", null },
                {"$fopen", null },

                // Simulation time functions
                {"$realtime",null },
                {"$stime",null },
                {"$time",null },

                // Conversion functions
                {"$bitstoreal",null },
                {"$realtobits",null },
                {"$itor",null },
                {"$rtoi",null },
                {"$signed",null },
                {"$unsigned",null },

                // Probabilistic distribution functions
                {"$dist_chi_square",null },
                {"$dist_erlang",null },
                {"$dist_exponential",null },
                {"$dist_normal",null },
                {"$dist_poisson",null },
                {"$dist_t",null },
                {"$dist_uniform",null },
                {"$random",null },

                // SystemVerilog
                // 18.13 Random number system functions and methods
                {"$urandom",null },
                {"$urandom_range",null },

                // Conversion functions (20.5)
                {"$bitstoshortreal",null },
                {"$shortrealtobits",null },
                {"$cast",null },
                // Data query functions (20.6)
                {"$bits",null },
                {"$isunbounded",null },
                {"$typename",null },
                // Array query functions (20.7)
                {"$unpacked_dimensions",null },
                {"$dimensions",null },
                {"$left",null },
                {"$right",null },
                {"$low",null },
                {"$high",null },
                {"$increment",null },
                {"$size",null },
                // Math functions (20.8)
                {"$clog2",null },
                {"$asin",null },
                {"$ln",null },
                {"$acos",null },
                {"$log10",null },
                {"$atan",null },
                {"$exp",null },
                {"$atan2",null },
                {"$sqrt",null },
                {"$hypot",null },
                {"$pow",null },
                {"$sinh",null },
                {"$floor",null },
                {"$cosh",null },
                {"$ceil",null },
                {"$tanh",null },
                {"$sin",null },
                {"$asinh",null },
                {"$cos",null },
                {"$acosh",null },
                {"$tan",null },
                {"$atanh",null },
                // Bit vector system functions (20.9)
                {"$countbits",null },
                {"$countones",null },
                {"$onehot",null },
                {"$onehot0",null },
                {"$isunknown",null },

                // Sampled value system functions (20.13)
                {"$sampled",null },
                {"$rose",null },
                {"$fell",null },
                {"$stable",null },
                {"$changed",null },
                {"$past",null },
                {"$past_gclk",null },
                {"$rose_gclk",null },
                {"$fell_gclk",null },
                {"$stable_gclk",null },
                {"$changed_gclk",null },
                {"$future_gclk",null },
                {"$rising_gclk",null },
                {"$falling_gclk",null },
                {"$steady_gclk",null },
                {"$changing_gclk",null },
                // Coverage control functions (20.14)
                {"$coverage_control",null },
                {"$coverage_get_max",null },
                {"$coverage_get",null },
                {"$coverage_merge",null },
                {"$coverage_save",null },
                {"$get_coverage",null },
                {"$set_coverage_db_name",null },
                {"$load_coverage_db",null },
                // Formatting data to a string (21.3.3)
                {"$sformatf",null },
                // I/O error status (21.3.7)
                {"$feof",null },

                // Command line input (21.6): $test$plusargs / $value$plusargs are
                // also usable in expressions, e.g. if ($test$plusargs("TEST")) ...
                {"$test$plusargs",null },
                {"$value$plusargs",null },
            };
        }
    }
}
