#include "../training.hpp"
#include "policy.hpp"

using namespace wsnn;
using namespace wsnn::deep;

namespace {
// A little-endian, length-prefixed stream preserves every alternative.
// Python samples training negatives after it verifies the full labels.
void pack(const wchar_t* src, const wchar_t* dst) {
    std::ifstream input{std::filesystem::path(src)};
    std::ofstream output(std::filesystem::path(dst),std::ios::binary);
    require(input.good() && output.good(),"Cannot open examples");
#ifdef WSNN_VALUE
    output.write("WSN4",4);
#else
    output.write("WSN3",4);
#endif
    auto emit = [&](uint32_t value) { output.write(reinterpret_cast<const char*>(&value),4); };
    emit(uint32_t(inputCount));
    std::string line;
    size_t count = 0, positions = 0;
    while (std::getline(input,line)) {
        const auto obj = parse(line);
        auto answer = label(obj.GetNamedObject(L"choice"));
        Options opts(board(obj));
        const auto& rows = opts.rows;
        auto at = std::find_if(rows.begin(),rows.end(),[&](const Candidate& c){return c.action == answer;});
        require(at != rows.end(),"Teacher order missing from legal candidates");
        emit(uint32_t(rows.size()));
        emit(uint32_t(at-rows.begin()));
        for (const auto& row : rows)
            output.write(reinterpret_cast<const char*>(row.x.data()),sizeof(float)*inputCount);
        count += rows.size();
        ++positions;
    }
    output.close();
    require(positions && input.eof() && output.good(),"Incomplete dataset");
    std::cout << positions << ' ' << count << '\n';
}
}

int wmain(int argc, wchar_t** argv) {
    try {
        winrt::init_apartment();
        std::ios::sync_with_stdio(false);
        std::cout << std::setprecision(9);
        std::wstring mode = argc > 1 ? argv[1] : L"";
        if (argc == 1) {
            runSession();
        } else if (mode == L"--schema" && argc == 2) {
            std::cout << "{\"id\":\"" << schema << "\",\"inputs\":";
            inputs(std::cout);
            std::cout << "}\n";
#ifdef WSNN_VALUE
        } else if (mode == L"--evaluate" && argc == 3) {
            auto net = readNetwork(argv[2]);
            std::string line;
            while (std::getline(std::cin,line)) {
                auto b = board(parse(line));
                Options options(b);
                Ranking ranking(b,net,options);
                PositionValue value(b,net,options.rows.front().x);
                std::cout << "{\"value\":" << value.before << ",\"state\":";
                numbers(std::cout,value.state);
                std::cout << ",\"rows\":[";
                for (size_t i=0; i<options.rows.size(); ++i) {
                    const auto& c = options.rows[i];
                    std::cout << (i ? "," : "") << "{\"action\":{";
                    order(std::cout,c.action);
                    std::cout << "},\"value\":" << value.after(c) << ",\"score\":" << ranking.scores[i] << '}';
                }
                std::cout << "]}\n";
            }
#endif
        } else if ((mode == L"--features" && argc == 2) || (mode == L"--score" && argc == 3)) {
            Network net;
            if (argc == 3) net = readNetwork(argv[2]);
            std::string line;
            while (std::getline(std::cin,line))
                printFeatures(std::cout,Options(board(parse(line))).rows,argc == 3 ? &net : nullptr);
        } else if (mode == L"--pack" && argc == 4) {
            pack(argv[2],argv[3]);
        } else throw std::runtime_error("Expected --schema, --features, --score FILE or --pack INPUT OUTPUT");
        return 0;
    } catch (const winrt::hresult_error& e) {
        std::cerr << "JSON error: " << winrt::to_string(e.message()) << '\n';
    } catch (const std::exception& e) {
        std::cerr << e.what() << '\n';
    }
    return 2;
}
