#include "training.hpp"
#include "engine.hpp"
#include <iomanip>

using namespace wsnn;

int wmain(int argc, wchar_t** argv) {
    try {
        winrt::init_apartment();
        std::ios::sync_with_stdio(false);
        std::cout << std::setprecision(9);
        std::wstring mode = argc > 1 ? argv[1] : L"";
        if (argc == 1) {
            serve();
        } else if (mode == L"--schema" && argc == 2) {
            std::cout << "{\"id\":\"" << schema << "\",\"inputs\":";
            inputs(std::cout);
            std::cout << "}\n";
        } else if ((mode == L"--features" && argc == 2) || (mode == L"--score" && argc == 3)) {
            Mlp model;
            if (argc == 3) model = load(argv[2]);
            std::string line;
            while (std::getline(std::cin,line))
                printFeatures(std::cout,candidates(board(parse(line))),argc == 3 ? &model : nullptr);
        } else if (mode == L"--train" && argc >= 6) {
            trainOrEvaluate(true,argc,argv);
        } else if (mode == L"--evaluate" && argc >= 4) {
            trainOrEvaluate(false,argc,argv);
        } else throw std::runtime_error("Expected --schema, --features, --score FILE, --train OUT EPOCHS SEED DATA... or --evaluate MODEL DATA...");
        return 0;
    } catch (const winrt::hresult_error& e) {
        std::cerr << "JSON error: " << winrt::to_string(e.message()) << '\n';
    } catch (const std::exception& e) {
        std::cerr << e.what() << '\n';
    }
    return 2;
}
